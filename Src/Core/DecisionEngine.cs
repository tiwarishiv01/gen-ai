using AgenticAI.Src.Models;
using AgenticAI.Src.Tools;

namespace AgenticAI.Src.Core
{
    public class DecisionContext
    {
        public string Goal { get; set; } = string.Empty;
        public List<string> AvailableActions { get; set; } = new();
        public Dictionary<string, object> CurrentState { get; set; } = new();
        public string MemoryContext { get; set; } = string.Empty;
        public List<string> ToolsAvailable { get; set; } = new();
        public double ConfidenceThreshold { get; set; } = 0.7;
    }

    public class Decision
    {
        public string Action { get; set; } = string.Empty;
        public Dictionary<string, object> Parameters { get; set; } = new();
        public string Reasoning { get; set; } = string.Empty;
        public double Confidence { get; set; }
        public string? ToolToUse { get; set; }
    }

    public interface IDecisionEngine
    {
        Task<Decision> MakeDecisionAsync(DecisionContext context);
    }

    public class LLMDecisionEngine : IDecisionEngine
    {
        private readonly OpenAI.Chat.ChatClient _chatClient;

        public LLMDecisionEngine(OpenAI.Chat.ChatClient chatClient)
        {
            _chatClient = chatClient;
        }

        public async Task<Decision> MakeDecisionAsync(DecisionContext context)
        {
            var systemPrompt = BuildDecisionPrompt(context);
            
            var messages = new List<OpenAI.Chat.ChatMessage>
            {
                new OpenAI.Chat.SystemChatMessage(systemPrompt),
                new OpenAI.Chat.UserChatMessage($"Goal: {context.Goal}\nCurrent situation requires a decision. What should I do next?")
            };

            var options = new OpenAI.Chat.ChatCompletionOptions
            {
                MaxOutputTokenCount = 1000,
                Temperature = 0.3f // Lower temperature for more consistent decisions
            };

            var response = await _chatClient.CompleteChatAsync(messages, options);
            var responseText = response.Value.Content[0].Text;

            return ParseDecisionResponse(responseText);
        }

        private string BuildDecisionPrompt(DecisionContext context)
        {
            var roleInfo = context.CurrentState.TryGetValue("role", out var role) ? role.ToString() : "general";
            
            return $@"You are an autonomous AI agent with access to memory and tools. Your role is to make rational decisions to achieve goals.

GOAL: {context.Goal}

YOUR ROLE: {roleInfo}

ROLE-BASED EFFICIENCY GUIDELINES:
1. CRITICAL FIRST CHECK: Is this request EXACTLY within your role? If not, immediately choose 'complete_goal' for redirect
2. STRICT BOUNDARY ENFORCEMENT: Your role '{roleInfo}' defines your EXACT scope - do not answer questions outside this scope
3. If request is clearly outside your expertise area, choose 'complete_goal' immediately (no tools, no research)
4. Only proceed with tools/research if the request is DIRECTLY related to your role
5. Maximum 1-2 tool uses for genuinely relevant requests only

STRICT DECISION FLOW:
- Step 1: Is this EXACTLY within my role scope? If NO → complete_goal (redirect)
- Step 2: If YES, can I answer directly? → complete_goal  
- Step 3: If need info, use ONE tool → use_tool
- Step 4: Synthesize and complete → complete_goal

IMPORTANT: Maintain strict role boundaries. Do not attempt to answer questions outside your expertise area.

MEMORY CONTEXT:
{context.MemoryContext}

AVAILABLE TOOLS:
{string.Join("\n", context.ToolsAvailable)}

AVAILABLE ACTIONS:
{string.Join("\n", context.AvailableActions)}

CURRENT STATE:
{string.Join("\n", context.CurrentState.Select(kvp => $"{kvp.Key}: {kvp.Value}"))}

DECISION GUIDELINES:
1. **Quick Assessment**: Can you answer directly? Do so immediately with 'complete_goal'
2. **Tool Efficiency**: Maximum 2 tool uses per goal - then synthesize and complete
3. **Role Alignment**: If request doesn't match your expertise, respond quickly and helpfully
4. **Synthesis Priority**: After any tool use, strongly prefer 'synthesize_information' over more tool use
5. **Avoid Loops**: If you've used any tool once, next action should usually be synthesis or completion
6. **Direct Value**: Focus on immediate, actionable responses rather than research depth

SMART FLOW:
Step 1: Direct answer possible? → complete_goal
Step 2: Need quick info? → use_tool (once only)
Step 3: Have any info? → synthesize_information
Step 4: Off-topic for my role? → complete_goal with helpful redirect

RESPONSE FORMAT:
Provide your decision in this JSON format:
{{
    ""action"": ""specific_action_to_take"",
    ""tool"": ""tool_name_if_using_tool"",
    ""parameters"": {{""param1"": ""value1"", ""param2"": ""value2""}},
    ""reasoning"": ""explanation_of_why_this_decision"",
    ""confidence"": 0.85
}}

Make a quick, efficient decision now:";
        }

        private Decision ParseDecisionResponse(string response)
        {
            try
            {
                // Try to extract JSON from the response
                var jsonStart = response.IndexOf('{');
                var jsonEnd = response.LastIndexOf('}');
                
                if (jsonStart >= 0 && jsonEnd > jsonStart)
                {
                    var jsonStr = response.Substring(jsonStart, jsonEnd - jsonStart + 1);
                    var parsed = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(jsonStr);
                    
                    if (parsed != null)
                    {
                        return new Decision
                        {
                            Action = parsed.GetValueOrDefault("action")?.ToString() ?? "think",
                            ToolToUse = parsed.GetValueOrDefault("tool")?.ToString(),
                            Parameters = ExtractParameters(parsed.GetValueOrDefault("parameters")),
                            Reasoning = parsed.GetValueOrDefault("reasoning")?.ToString() ?? "No reasoning provided",
                            Confidence = double.TryParse(parsed.GetValueOrDefault("confidence")?.ToString(), out var conf) ? conf : 0.5
                        };
                    }
                }
            }
            catch (Exception ex)
            {
                // Fallback to text parsing if JSON parsing fails
                Console.WriteLine($"JSON parsing failed: {ex.Message}");
            }

            // Fallback: simple text-based decision
            return new Decision
            {
                Action = "think",
                Reasoning = $"Unable to parse structured decision. Raw response: {response}",
                Confidence = 0.3,
                Parameters = new Dictionary<string, object>()
            };
        }

        private Dictionary<string, object> ExtractParameters(object? parametersObj)
        {
            if (parametersObj == null) return new Dictionary<string, object>();
            
            try
            {
                if (parametersObj is System.Text.Json.JsonElement jsonElement)
                {
                    var result = new Dictionary<string, object>();
                    foreach (var property in jsonElement.EnumerateObject())
                    {
                        result[property.Name] = property.Value.ToString();
                    }
                    return result;
                }
            }
            catch
            {
                // Ignore parsing errors
            }
            
            return new Dictionary<string, object>();
        }
    }

    public class ReflectiveDecisionEngine : IDecisionEngine
    {
        private readonly IDecisionEngine _primaryEngine;
        private readonly MemoryStore _memoryStore;

        public ReflectiveDecisionEngine(IDecisionEngine primaryEngine, MemoryStore memoryStore)
        {
            _primaryEngine = primaryEngine;
            _memoryStore = memoryStore;
        }

        public async Task<Decision> MakeDecisionAsync(DecisionContext context)
        {
            // Get initial decision
            var decision = await _primaryEngine.MakeDecisionAsync(context);
            
            // Reflect on the decision based on past similar decisions
            var similarDecisions = _memoryStore.SearchMemories($"decision: {decision.Action}", 5);
            
            if (similarDecisions.Any())
            {
                // Analyze past outcomes and adjust confidence
                var pastSuccesses = similarDecisions.Count(m => m.Content.Contains("success"));
                var totalPast = similarDecisions.Count;
                var successRate = (double)pastSuccesses / totalPast;
                
                // Adjust confidence based on historical success
                decision.Confidence = (decision.Confidence + successRate) / 2;
                
                if (successRate < 0.3)
                {
                    decision.Reasoning += $" (Warning: Similar decisions had {successRate:P0} success rate in the past)";
                }
            }
            
            // Store the decision in memory for future reflection
            _memoryStore.AddMemory(
                $"decision: {decision.Action} - {decision.Reasoning}", 
                MemoryType.Thought, 
                decision.Confidence
            );
            
            return decision;
        }
    }
}
