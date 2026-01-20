using System.Text.Json;

namespace AgenticAI.Src.Tools
{
    public interface ITool
    {
        string Name { get; }
        string Description { get; }
        Task<ToolResult> ExecuteAsync(Dictionary<string, object> parameters);
        List<ToolParameter> GetParameters();
    }

    public class ToolParameter
    {
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public bool Required { get; set; } = false;
        public object? DefaultValue { get; set; }
    }

    public class ToolResult
    {
        public bool Success { get; set; }
        public string? Result { get; set; }
        public string? Error { get; set; }
        public Dictionary<string, object> Data { get; set; } = new();
    }

    // Calculator Tool
    public class CalculatorTool : ITool
    {
        public string Name => "calculator";
        public string Description => "Performs mathematical calculations with basic arithmetic operations";

        public Task<ToolResult> ExecuteAsync(Dictionary<string, object> parameters)
        {
            try
            {
                var expression = parameters["expression"].ToString();
                var result = EvaluateExpression(expression!);
                
                return Task.FromResult(new ToolResult
                {
                    Success = true,
                    Result = result.ToString(),
                    Data = new Dictionary<string, object> { ["calculation"] = expression!, ["result"] = result }
                });
            }
            catch (Exception ex)
            {
                return Task.FromResult(new ToolResult
                {
                    Success = false,
                    Error = ex.Message
                });
            }
        }

        public List<ToolParameter> GetParameters()
        {
            return new List<ToolParameter>
            {
                new() { Name = "expression", Type = "string", Description = "Mathematical expression to evaluate", Required = true }
            };
        }

        private double EvaluateExpression(string expression)
        {
            // Simple expression evaluator (for demo - in production use a proper math parser)
            var dataTable = new System.Data.DataTable();
            var result = dataTable.Compute(expression, null);
            return Convert.ToDouble(result);
        }
    }

    // Web Search Tool (Simulated)
    public class WebSearchTool : ITool
    {
        public string Name => "web_search";
        public string Description => "Searches the web for information on a given topic";

        public async Task<ToolResult> ExecuteAsync(Dictionary<string, object> parameters)
        {
            try
            {
                var query = parameters["query"].ToString();
                
                // Simulate web search with more realistic, topic-specific results
                await Task.Delay(1000); // Simulate API call
                
                var mockResults = GenerateTopicSpecificResults(query!);

                return new ToolResult
                {
                    Success = true,
                    Result = string.Join("\n\n", mockResults),
                    Data = new Dictionary<string, object> 
                    { 
                        ["query"] = query!, 
                        ["results_count"] = mockResults.Count,
                        ["results"] = mockResults
                    }
                };
            }
            catch (Exception ex)
            {
                return new ToolResult
                {
                    Success = false,
                    Error = ex.Message
                };
            }
        }

        private List<string> GenerateTopicSpecificResults(string query)
        {
            var results = new List<string>();
            var queryLower = query.ToLower();

            // Generate more realistic and helpful search results based on the query
            if (queryLower.Contains("java") && queryLower.Contains("multithreading"))
            {
                results.Add("Java Multithreading Fundamentals: Java provides built-in support for multithreading through the Thread class and Runnable interface. Key concepts include thread creation, synchronization, and lifecycle management.");
                results.Add("Thread Safety in Java: Achieving thread safety through synchronization mechanisms like synchronized blocks, volatile keyword, and concurrent collections. Understanding race conditions and deadlocks.");
                results.Add("Java Concurrency Utilities: The java.util.concurrent package offers advanced tools like ExecutorService, ThreadPoolExecutor, CountDownLatch, and Semaphore for efficient multithreading.");
            }
            else if (queryLower.Contains("programming") || queryLower.Contains("code"))
            {
                results.Add($"Programming Best Practices for {query}: Modern development approaches, design patterns, and optimization techniques.");
                results.Add($"Common Challenges in {query}: Typical problems developers face and proven solutions from the community.");
                results.Add($"Advanced {query} Techniques: Deep-dive into advanced concepts and performance optimization strategies.");
            }
            else if (queryLower.Contains("ai") || queryLower.Contains("artificial intelligence"))
            {
                results.Add($"AI Fundamentals: {query} - Understanding core concepts, algorithms, and practical applications in modern AI systems.");
                results.Add($"Machine Learning in {query}: How ML techniques are applied, including supervised, unsupervised, and reinforcement learning approaches.");
                results.Add($"Future of {query}: Emerging trends, ethical considerations, and the evolving landscape of artificial intelligence.");
            }
            else
            {
                // Generic results for other topics
                results.Add($"Comprehensive Guide to {query}: Essential concepts, key principles, and practical applications explained clearly.");
                results.Add($"Latest Developments in {query}: Recent advances, industry trends, and emerging best practices in the field.");
                results.Add($"Expert Analysis on {query}: Professional insights, case studies, and real-world implementation strategies.");
            }

            return results;
        }

        public List<ToolParameter> GetParameters()
        {
            return new List<ToolParameter>
            {
                new() { Name = "query", Type = "string", Description = "Search query", Required = true },
                new() { Name = "max_results", Type = "int", Description = "Maximum number of results", Required = false, DefaultValue = 5 }
            };
        }
    }

    // Note Taking Tool
    public class NoteTakingTool : ITool
    {
        private readonly Dictionary<string, List<string>> _notes = new();

        public string Name => "note_taking";
        public string Description => "Takes and retrieves notes for later reference";

        public Task<ToolResult> ExecuteAsync(Dictionary<string, object> parameters)
        {
            try
            {
                var action = parameters["action"].ToString();
                var topic = parameters["topic"].ToString();

                switch (action?.ToLower())
                {
                    case "add":
                        var content = parameters["content"].ToString();
                        AddNote(topic!, content!);
                        return Task.FromResult(new ToolResult
                        {
                            Success = true,
                            Result = $"Note added to topic '{topic}'",
                            Data = new Dictionary<string, object> { ["topic"] = topic!, ["content"] = content! }
                        });

                    case "get":
                        var notes = GetNotes(topic!);
                        return Task.FromResult(new ToolResult
                        {
                            Success = true,
                            Result = string.Join("\n", notes),
                            Data = new Dictionary<string, object> { ["topic"] = topic!, ["notes"] = notes }
                        });

                    case "list":
                        var topics = _notes.Keys.ToList();
                        return Task.FromResult(new ToolResult
                        {
                            Success = true,
                            Result = string.Join(", ", topics),
                            Data = new Dictionary<string, object> { ["topics"] = topics }
                        });

                    default:
                        return Task.FromResult(new ToolResult
                        {
                            Success = false,
                            Error = "Invalid action. Use 'add', 'get', or 'list'"
                        });
                }
            }
            catch (Exception ex)
            {
                return Task.FromResult(new ToolResult
                {
                    Success = false,
                    Error = ex.Message
                });
            }
        }

        public List<ToolParameter> GetParameters()
        {
            return new List<ToolParameter>
            {
                new() { Name = "action", Type = "string", Description = "Action to perform: add, get, list", Required = true },
                new() { Name = "topic", Type = "string", Description = "Topic/category for the note", Required = false },
                new() { Name = "content", Type = "string", Description = "Note content (required for 'add' action)", Required = false }
            };
        }

        private void AddNote(string topic, string content)
        {
            if (!_notes.ContainsKey(topic))
            {
                _notes[topic] = new List<string>();
            }
            _notes[topic].Add($"[{DateTime.Now:yyyy-MM-dd HH:mm}] {content}");
        }

        private List<string> GetNotes(string topic)
        {
            return _notes.ContainsKey(topic) ? _notes[topic] : new List<string>();
        }
    }

    // Tool Manager
    public class ToolManager
    {
        private readonly Dictionary<string, ITool> _tools = new();

        public ToolManager()
        {
            RegisterDefaultTools();
        }

        private void RegisterDefaultTools()
        {
            RegisterTool(new CalculatorTool());
            RegisterTool(new WebSearchTool());
            RegisterTool(new NoteTakingTool());
        }

        public void RegisterTool(ITool tool)
        {
            _tools[tool.Name] = tool;
        }

        public ITool? GetTool(string name)
        {
            return _tools.GetValueOrDefault(name);
        }

        public List<ITool> GetAllTools()
        {
            return _tools.Values.ToList();
        }

        public async Task<ToolResult> ExecuteToolAsync(string toolName, Dictionary<string, object> parameters)
        {
            var tool = GetTool(toolName);
            if (tool == null)
            {
                return new ToolResult
                {
                    Success = false,
                    Error = $"Tool '{toolName}' not found"
                };
            }

            return await tool.ExecuteAsync(parameters);
        }

        public string GetToolsDescription()
        {
            var descriptions = _tools.Values.Select(tool =>
            {
                var parameters = string.Join(", ", tool.GetParameters().Select(p => 
                    $"{p.Name}({p.Type}){(p.Required ? "*" : "")}"));
                return $"- {tool.Name}: {tool.Description}\n  Parameters: {parameters}";
            });

            return string.Join("\n", descriptions);
        }
    }
}
