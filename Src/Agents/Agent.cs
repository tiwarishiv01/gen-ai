using AgenticAI.Src.Models;
using AgenticAI.Src.Tools;
using AgenticAI.Src.Core;
using OpenAI.Chat;

namespace AgenticAI.Src.Agents
{
    public class Agent
    {
        public string Id { get; }
        public string Name { get; set; }
        public string Role { get; set; }
        public MemoryStore Memory { get; }
        public ToolManager ToolManager { get; }
        public IDecisionEngine DecisionEngine { get; set; }
        public AgentState State { get; set; }
        public List<string> Goals { get; set; }
        public Dictionary<string, object> Context { get; set; }

        private readonly ChatClient _chatClient;

        public Agent(string name, string role, ChatClient chatClient, IDecisionEngine? decisionEngine = null)
        {
            Id = Guid.NewGuid().ToString();
            Name = name;
            Role = role;
            Memory = new MemoryStore();
            ToolManager = new ToolManager();
            DecisionEngine = decisionEngine ?? new LLMDecisionEngine(chatClient);
            State = AgentState.Idle;
            Goals = new List<string>();
            Context = new Dictionary<string, object>();
            _chatClient = chatClient;
        }

        public async Task<string> ProcessInputAsync(string input)
        {
            try
            {
                State = AgentState.Thinking;
                
                // Store the input in memory
                Memory.AddMemory($"Received input: {input}", MemoryType.Observation, 0.8);
                
                // Analyze the input and determine if it's a new goal or a query
                var analysis = await AnalyzeInputAsync(input);
                
                if (analysis.IsNewGoal)
                {
                    Goals.Add(analysis.Goal);
                    Memory.AddMemory($"New goal set: {analysis.Goal}", MemoryType.Goal, 0.9);
                    return await PursueGoalAsync(analysis.Goal);
                }
                else
                {
                    return await RespondToQueryAsync(input);
                }
            }
            catch (Exception ex)
            {
                State = AgentState.Error;
                Memory.AddMemory($"Error processing input: {ex.Message}", MemoryType.Observation, 0.6);
                return $"I encountered an error: {ex.Message}";
            }
            finally
            {
                State = AgentState.Idle;
            }
        }

        private async Task<InputAnalysis> AnalyzeInputAsync(string input)
        {
            var systemPrompt = $@"You are {Name}, a {Role}. Analyze the user input to determine if it's:
1. A new goal/task to pursue
2. A question/query to answer

Respond with JSON:
{{
    ""is_new_goal"": true/false,
    ""goal"": ""extracted goal if applicable"",
    ""intent"": ""description of user intent""
}}";

            var messages = new List<ChatMessage>
            {
                new SystemChatMessage(systemPrompt),
                new UserChatMessage(input)
            };

            var response = await _chatClient.CompleteChatAsync(messages);
            var responseText = response.Value.Content[0].Text;

            try
            {
                var jsonStart = responseText.IndexOf('{');
                var jsonEnd = responseText.LastIndexOf('}');
                
                if (jsonStart >= 0 && jsonEnd > jsonStart)
                {
                    var jsonStr = responseText.Substring(jsonStart, jsonEnd - jsonStart + 1);
                    var parsed = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(jsonStr);
                    
                    if (parsed != null)
                    {
                        return new InputAnalysis
                        {
                            IsNewGoal = bool.Parse(parsed.GetValueOrDefault("is_new_goal")?.ToString() ?? "false"),
                            Goal = parsed.GetValueOrDefault("goal")?.ToString() ?? input,
                            Intent = parsed.GetValueOrDefault("intent")?.ToString() ?? "Unknown intent"
                        };
                    }
                }
            }
            catch
            {
                // Fallback analysis
            }

            return new InputAnalysis
            {
                IsNewGoal = input.ToLower().Contains("help") || input.ToLower().Contains("do") || input.ToLower().Contains("create"),
                Goal = input,
                Intent = "General request"
            };
        }

        private async Task<string> PursueGoalAsync(string goal)
        {
            State = AgentState.Working;
            var steps = new List<string>();
            var maxSteps = 5; // Reduced for efficiency  
            var currentStep = 0;
            var toolUsageCount = new Dictionary<string, int>();

            Memory.AddMemory($"Starting to pursue goal: {goal}", MemoryType.Plan, 0.9);

            // Quick role alignment check - if goal is completely unrelated to role, exit early
            if (!string.IsNullOrEmpty(Role))
            {
                var roleAlignmentCheck = CheckRoleAlignment(goal);
                if (roleAlignmentCheck.ShouldRedirect)
                {
                    State = AgentState.Idle;
                    var quickResponse = roleAlignmentCheck.RedirectMessage;
                    Memory.AddMemory($"Quick redirect for off-topic request: {quickResponse}", MemoryType.Result, 0.9);
                    return quickResponse;
                }
            }

            while (currentStep < maxSteps)
            {
                currentStep++;
                
                // Create decision context with enhanced state tracking
                var context = new DecisionContext
                {
                    Goal = goal,
                    MemoryContext = Memory.GetMemoryContext(),
                    ToolsAvailable = ToolManager.GetAllTools().Select(t => $"{t.Name}: {t.Description}").ToList(),
                    AvailableActions = new List<string> 
                    { 
                        "use_tool", 
                        "think", 
                        "plan_next_step", 
                        "complete_goal", 
                        "need_more_info",
                        "synthesize_information"
                    },
                    CurrentState = new Dictionary<string, object>(Context)
                    {
                        ["current_step"] = currentStep,
                        ["max_steps"] = maxSteps,
                        ["tool_usage"] = string.Join(", ", toolUsageCount.Select(kvp => $"{kvp.Key}: {kvp.Value} times")),
                        ["progress"] = $"Step {currentStep} of {maxSteps}",
                        ["role"] = Role ?? "general"
                    }
                };

                // Make a decision
                var decision = await DecisionEngine.MakeDecisionAsync(context);
                Memory.AddMemory($"Decision made: {decision.Action} - {decision.Reasoning}", MemoryType.Thought, decision.Confidence);

                // Track tool usage with stricter limits
                if (decision.Action == "use_tool" && !string.IsNullOrEmpty(decision.ToolToUse))
                {
                    toolUsageCount[decision.ToolToUse] = toolUsageCount.GetValueOrDefault(decision.ToolToUse, 0) + 1;
                    
                    // Much stricter tool usage limits for efficiency
                    if (toolUsageCount[decision.ToolToUse] > 2 || toolUsageCount.Values.Sum() > 3)
                    {
                        var synthesisResult = await SynthesizeInformationAsync(goal);
                        steps.Add($"Step {currentStep}: synthesize_information - {synthesisResult}");
                        Memory.AddMemory($"Forced synthesis after tool limit reached: {synthesisResult}", MemoryType.Result, 0.8);
                        break;
                    }
                }

                // Execute the decision
                var result = await ExecuteDecisionAsync(decision, goal);
                steps.Add($"Step {currentStep}: {decision.Action} - {result}");
                
                Memory.AddMemory($"Action result: {result}", MemoryType.Result, 0.7);

                // More aggressive completion conditions
                if (decision.Action == "complete_goal" || 
                    decision.Action == "synthesize_information" || 
                    decision.Confidence < 0.4 ||  // Higher threshold for early exit
                    currentStep >= maxSteps - 1 ||
                    result.Contains("I don't have") ||  // Common patterns indicating limitation
                    result.Contains("outside my expertise") ||
                    result.Contains("not my specialty"))
                {
                    // If we haven't completed yet but have information, synthesize it
                    if (decision.Action != "complete_goal" && decision.Action != "synthesize_information")
                    {
                        var finalSynthesis = await SynthesizeInformationAsync(goal);
                        steps.Add($"Final synthesis: {finalSynthesis}");
                        Memory.AddMemory($"Final goal synthesis: {finalSynthesis}", MemoryType.Result, 0.9);
                    }
                    break;
                }

                // Brief pause to prevent runaway execution
                await Task.Delay(50); // Reduced delay
            }

            State = AgentState.Idle;
            var summary = $"Goal pursuit completed in {currentStep} steps:\n" + string.Join("\n", steps);
            Memory.AddMemory($"Goal completed: {goal}. Summary: {summary}", MemoryType.Result, 0.8);
            
            return summary;
        }

        private (bool ShouldRedirect, string RedirectMessage) CheckRoleAlignment(string goal)
        {
            // If no role is defined, allow any request
            if (string.IsNullOrEmpty(Role))
            {
                return (false, string.Empty);
            }

            // Use AI to strictly determine if the goal aligns with the agent's role
            return CheckStrictRoleAlignmentWithAI(goal);
        }

        private (bool ShouldRedirect, string RedirectMessage) CheckStrictRoleAlignmentWithAI(string goal)
        {
            try
            {
                // Create a very strict alignment check prompt
                var alignmentPrompt = $@"You are a STRICT role boundary enforcer. Your job is to determine if a request is EXACTLY within an agent's defined expertise area.

AGENT ROLE: {Role}
USER REQUEST: {goal}

STRICT RULES:
1. If the request is not DIRECTLY related to the agent's stated role, it's a MISMATCH
2. Be VERY conservative - when in doubt, choose MISMATCH
3. Only allow requests that are CLEARLY within the agent's expertise domain
4. Consider the agent's role title literally - don't interpret broadly

EXAMPLES:
- 'Coding Assistant' should ONLY handle programming/software questions
- 'Cooking Assistant' should ONLY handle food/recipe/culinary questions  
- 'Financial Advisor' should ONLY handle money/investment/finance questions
- 'Sports Coach' should ONLY handle fitness/exercise/sports questions

If the request is about a different domain than the agent's role, it's automatically a MISMATCH.

Respond with EXACTLY this format:
ALIGNMENT: [MATCH/MISMATCH]
CONFIDENCE: [HIGH/MEDIUM/LOW]
REASON: [One sentence explanation]

Be STRICT - err on the side of MISMATCH to maintain clear role boundaries.";

                var messages = new List<ChatMessage>
                {
                    ChatMessage.CreateSystemMessage("You are a strict role boundary enforcer. Be conservative and maintain clear expertise boundaries. When in doubt, choose MISMATCH."),
                    ChatMessage.CreateUserMessage(alignmentPrompt)
                };

                var options = new ChatCompletionOptions
                {
                    MaxOutputTokenCount = 100,
                    Temperature = 0.0f // No creativity - strict evaluation only
                };

                // Make a synchronous call for quick evaluation
                var task = _chatClient.CompleteChatAsync(messages, options);
                task.Wait(TimeSpan.FromSeconds(5)); // Quick timeout

                if (task.IsCompletedSuccessfully)
                {
                    var response = task.Result.Value.Content[0].Text;
                    
                    // If it's a mismatch OR we can't clearly determine it's a match, redirect
                    if (response.Contains("ALIGNMENT: MISMATCH") || 
                        response.Contains("CONFIDENCE: LOW") ||
                        !response.Contains("ALIGNMENT: MATCH"))
                    {
                        return (true, $"I'm a {Role} and I can only assist with questions directly related to my specific area of expertise. Your request appears to be outside my scope. Please consult an appropriate specialist for this type of question.");
                    }
                }
                else
                {
                    // If AI check times out or fails, be conservative and redirect
                    return (true, $"I'm a {Role} and I need to stay focused on my specific expertise area. For questions outside my scope, please consult the appropriate specialist.");
                }
            }
            catch (Exception)
            {
                // If AI check fails completely, be conservative and redirect unless it's obviously related
                return CheckConservativeKeywordAlignment(goal);
            }

            return (false, string.Empty);
        }

        private (bool ShouldRedirect, string RedirectMessage) CheckConservativeKeywordAlignment(string goal)
        {
            var roleKeywords = Role?.ToLower().Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries) ?? new string[0];
            var goalLower = goal.ToLower();
            
            // Only allow if there's a DIRECT keyword match from the role in the goal
            if (roleKeywords.Any(keyword => keyword.Length > 2 && goalLower.Contains(keyword)))
            {
                return (false, string.Empty);
            }

            // If no direct keyword match, redirect to maintain strict boundaries
            return (true, $"I'm a {Role} and I can only assist with questions directly related to my specific expertise area. Your request doesn't appear to be within my scope. Please consult an appropriate specialist for this type of question.");
        }

        private async Task<string> SynthesizeInformationAsync(string goal)
        {
            var memoryContext = Memory.GetMemoryContext(10); // Get more context for synthesis
            
            var messages = new List<ChatMessage>
            {
                new SystemChatMessage($@"You are {Name}, a {Role}. 

Your goal was: {goal}

Based on your memory and the information you've gathered, provide a comprehensive, well-structured answer to the original goal. 

FORMATTING REQUIREMENTS:
- Use **bold text** for important concepts and headings
- Use bullet points (- ) for lists
- Use numbered lists (1. 2. 3.) for step-by-step processes
- Structure your response with clear sections
- Use markdown formatting throughout

CONTENT REQUIREMENTS:
- Synthesize and analyze the information you've collected
- Provide actionable insights and clear explanations
- Don't just repeat search results - add value through analysis
- Structure your response logically with clear headings
- Be concise but thorough
- Include practical examples where relevant"),
                new UserChatMessage($"Memory context: {memoryContext}\n\nPlease provide a complete, well-formatted answer to: {goal}")
            };

            var response = await _chatClient.CompleteChatAsync(messages);
            return FormatResponse(response.Value.Content[0].Text);
        }

        private string FormatResponse(string response)
        {
            // Ensure the response has proper markdown formatting
            if (!response.Contains("**") && !response.Contains("##"))
            {
                // Add basic structure if none exists
                var lines = response.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length > 1)
                {
                    var formatted = new List<string>();
                    var firstLine = lines[0];
                    
                    // Make first line a heading if it's not already
                    if (!firstLine.StartsWith("#") && !firstLine.Contains("**"))
                    {
                        formatted.Add($"## {firstLine}");
                    }
                    else
                    {
                        formatted.Add(firstLine);
                    }
                    
                    // Add remaining content
                    formatted.AddRange(lines.Skip(1));
                    
                    return string.Join("\n\n", formatted);
                }
            }
            
            return response;
        }

        private async Task<string> ExecuteDecisionAsync(Decision decision, string goal)
        {
            try
            {
                switch (decision.Action.ToLower())
                {
                    case "use_tool":
                        if (!string.IsNullOrEmpty(decision.ToolToUse))
                        {
                            var toolResult = await ToolManager.ExecuteToolAsync(decision.ToolToUse, decision.Parameters);
                            return toolResult.Success ? toolResult.Result ?? "Tool executed successfully" : $"Tool error: {toolResult.Error}";
                        }
                        return "No tool specified";

                    case "think":
                        var thought = await GenerateThoughtAsync(decision.Reasoning);
                        Memory.AddMemory($"Thought: {thought}", MemoryType.Thought, 0.6);
                        return thought;

                    case "plan_next_step":
                        var plan = await GeneratePlanAsync();
                        Memory.AddMemory($"Plan: {plan}", MemoryType.Plan, 0.7);
                        return plan;

                    case "synthesize_information":
                        var synthesis = await SynthesizeInformationAsync(Goals.LastOrDefault() ?? "current task");
                        Memory.AddMemory($"Information synthesis: {synthesis}", MemoryType.Result, 0.9);
                        return synthesis;

                    case "complete_goal":
                        // Check if this is an off-topic request that should be redirected
                        if (!string.IsNullOrEmpty(Role))
                        {
                            // Use the current goal that we're pursuing
                            var currentGoal = goal; // 'goal' is the parameter from PursueGoalAsync
                            var roleCheck = CheckRoleAlignment(currentGoal);
                            if (roleCheck.ShouldRedirect)
                            {
                                return FormatResponse(roleCheck.RedirectMessage);
                            }
                        }
                        
                        // If not off-topic, generate a proper completion response
                        var completionResponse = await RespondToQueryAsync(goal);
                        return FormatResponse(completionResponse);

                    case "need_more_info":
                        return "More information needed to proceed";

                    default:
                        return $"Executed action: {decision.Action}";
                }
            }
            catch (Exception ex)
            {
                return $"Error executing decision: {ex.Message}";
            }
        }

        private async Task<string> GenerateThoughtAsync(string context)
        {
            var messages = new List<ChatMessage>
            {
                new SystemChatMessage($"You are {Name}, a {Role}. Generate a thoughtful reflection on the current situation."),
                new UserChatMessage($"Context: {context}\nMemory: {Memory.GetMemoryContext(3)}\nWhat are you thinking?")
            };

            var response = await _chatClient.CompleteChatAsync(messages);
            return response.Value.Content[0].Text;
        }

        private async Task<string> GeneratePlanAsync()
        {
            var messages = new List<ChatMessage>
            {
                new SystemChatMessage($"You are {Name}, a {Role}. Create a plan for the next steps."),
                new UserChatMessage($"Current goals: {string.Join(", ", Goals)}\nMemory: {Memory.GetMemoryContext(5)}\nWhat should be done next?")
            };

            var response = await _chatClient.CompleteChatAsync(messages);
            return response.Value.Content[0].Text;
        }

        private async Task<string> RespondToQueryAsync(string query)
        {
            var memoryContext = Memory.GetMemoryContext();
            var availableTools = ToolManager.GetToolsDescription();

            var messages = new List<ChatMessage>
            {
                new SystemChatMessage($@"You are {Name}, a {Role}. 
                
Your memory: {memoryContext}
Available tools: {availableTools}

FORMATTING REQUIREMENTS:
- Use **bold text** for important concepts and key terms
- Use bullet points (- ) for lists and key points
- Use numbered lists (1. 2. 3.) for step-by-step processes
- Structure your response with clear sections using ## headings
- Use markdown formatting throughout for better readability

Respond helpfully to the user's query. If you need to use tools, explain what you're doing. 
Provide well-structured, formatted responses that are easy to read and understand."),
                new UserChatMessage(query)
            };

            var response = await _chatClient.CompleteChatAsync(messages);
            var answer = FormatResponse(response.Value.Content[0].Text);
            
            Memory.AddMemory($"Answered query: {query} -> {answer}", MemoryType.Result, 0.7);
            return answer;
        }
    }

    public enum AgentState
    {
        Idle,
        Thinking,
        Working,
        Error
    }

    public class InputAnalysis
    {
        public bool IsNewGoal { get; set; }
        public string Goal { get; set; } = string.Empty;
        public string Intent { get; set; } = string.Empty;
    }

    public class AgentManager
    {
        private readonly Dictionary<string, Agent> _agents = new();
        private readonly ChatClient _chatClient;

        public AgentManager(ChatClient chatClient)
        {
            _chatClient = chatClient;
        }

        public Agent CreateAgent(string name, string role)
        {
            var agent = new Agent(name, role, _chatClient);
            _agents[agent.Id] = agent;
            return agent;
        }

        public Agent? GetAgent(string id)
        {
            return _agents.GetValueOrDefault(id);
        }

        public List<Agent> GetAllAgents()
        {
            return _agents.Values.ToList();
        }

        public bool RemoveAgent(string id)
        {
            return _agents.Remove(id);
        }

        public async Task<string> CoordinateAgentsAsync(string task, List<string> agentIds)
        {
            var selectedAgents = agentIds.Select(id => _agents.GetValueOrDefault(id)).Where(a => a != null).ToList();
            
            if (!selectedAgents.Any())
            {
                return "No valid agents found for coordination";
            }

            var results = new List<string>();
            
            foreach (var agent in selectedAgents)
            {
                var result = await agent!.ProcessInputAsync(task);
                results.Add($"{agent.Name}: {result}");
            }

            return string.Join("\n\n", results);
        }
    }
}
