using Microsoft.AspNetCore.Mvc;
using AgenticAI.Src.Agents;
using AgenticAI.Src.Models;

namespace AgenticAI.Src.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AgentsController : ControllerBase
    {
        private readonly AgentManager _agentManager;

        public AgentsController(AgentManager agentManager)
        {
            _agentManager = agentManager;
        }

        [HttpGet]
        public ActionResult<List<AgentInfo>> GetAgents()
        {
            var agents = _agentManager.GetAllAgents();
            var agentInfos = agents.Select(a => new AgentInfo
            {
                Id = a.Id,
                Name = a.Name,
                Role = a.Role,
                State = a.State.ToString(),
                Goals = a.Goals,
                MemoryCount = a.Memory.GetRecentMemories(1000).Count
            }).ToList();

            return Ok(agentInfos);
        }

        [HttpPost]
        public ActionResult<AgentInfo> CreateAgent([FromBody] CreateAgentRequest request)
        {
            if (string.IsNullOrEmpty(request.Name) || string.IsNullOrEmpty(request.Role))
            {
                return BadRequest("Name and Role are required");
            }

            var agent = _agentManager.CreateAgent(request.Name, request.Role);
            
            return Ok(new AgentInfo
            {
                Id = agent.Id,
                Name = agent.Name,
                Role = agent.Role,
                State = agent.State.ToString(),
                Goals = agent.Goals,
                MemoryCount = 0
            });
        }

        [HttpPost("{agentId}/chat")]
        public async Task<ActionResult<ChatResponse>> ChatWithAgent(string agentId, [FromBody] ChatRequest request)
        {
            var agent = _agentManager.GetAgent(agentId);
            if (agent == null)
            {
                return NotFound($"Agent with ID {agentId} not found");
            }

            if (string.IsNullOrEmpty(request.Message))
            {
                return BadRequest("Message is required");
            }

            try
            {
                var response = await agent.ProcessInputAsync(request.Message);
                
                return Ok(new ChatResponse
                {
                    AgentId = agent.Id,
                    AgentName = agent.Name,
                    Response = response,
                    Timestamp = DateTime.UtcNow
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Error processing request: {ex.Message}");
            }
        }

        [HttpGet("{agentId}/memory")]
        public ActionResult<List<MemoryInfo>> GetAgentMemory(string agentId, [FromQuery] int count = 10)
        {
            var agent = _agentManager.GetAgent(agentId);
            if (agent == null)
            {
                return NotFound($"Agent with ID {agentId} not found");
            }

            var memories = agent.Memory.GetRecentMemories(count);
            var memoryInfos = memories.Select(m => new MemoryInfo
            {
                Id = m.Id,
                Content = m.Content,
                Type = m.Type.ToString(),
                Importance = m.Importance,
                Timestamp = m.Timestamp,
                AccessCount = m.AccessCount
            }).ToList();

            return Ok(memoryInfos);
        }

        [HttpPost("{agentId}/goals")]
        public ActionResult AddGoal(string agentId, [FromBody] AddGoalRequest request)
        {
            var agent = _agentManager.GetAgent(agentId);
            if (agent == null)
            {
                return NotFound($"Agent with ID {agentId} not found");
            }

            if (string.IsNullOrEmpty(request.Goal))
            {
                return BadRequest("Goal is required");
            }

            agent.Goals.Add(request.Goal);
            agent.Memory.AddMemory($"New goal added: {request.Goal}", MemoryType.Goal, 0.9);

            return Ok($"Goal '{request.Goal}' added to agent {agent.Name}");
        }

        [HttpPost("coordinate")]
        public async Task<ActionResult<CoordinationResponse>> CoordinateAgents([FromBody] CoordinationRequest request)
        {
            if (string.IsNullOrEmpty(request.Task))
            {
                return BadRequest("Task is required");
            }

            if (request.AgentIds == null || !request.AgentIds.Any())
            {
                return BadRequest("At least one agent ID is required");
            }

            try
            {
                var result = await _agentManager.CoordinateAgentsAsync(request.Task, request.AgentIds);
                
                return Ok(new CoordinationResponse
                {
                    Task = request.Task,
                    Result = result,
                    AgentIds = request.AgentIds,
                    Timestamp = DateTime.UtcNow
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Error coordinating agents: {ex.Message}");
            }
        }

        [HttpDelete("{agentId}")]
        public ActionResult DeleteAgent(string agentId)
        {
            var agent = _agentManager.GetAgent(agentId);
            if (agent == null)
            {
                return NotFound($"Agent with ID {agentId} not found");
            }

            _agentManager.RemoveAgent(agentId);
            
            return Ok(new { message = $"Agent {agent.Name} has been deleted successfully" });
        }

        // NEW: Direct web search endpoint (uses the agent's registered web_search tool)
        [HttpGet("{agentId}/search")]
        public async Task<ActionResult<SearchResponse>> SearchWithAgent(string agentId, [FromQuery] string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return BadRequest("Query is required");
            }

            var agent = _agentManager.GetAgent(agentId);
            if (agent == null)
            {
                return NotFound($"Agent with ID {agentId} not found");
            }

            // Ensure the web_search tool exists
            var tool = agent.ToolManager.GetTool("web_search");
            if (tool == null)
            {
                return StatusCode(500, "web_search tool is not registered for this agent");
            }

            try
            {
                var parameters = new Dictionary<string, object>
                {
                    ["query"] = query,
                    ["max_results"] = 5
                };

                var result = await tool.ExecuteAsync(parameters);
                if (!result.Success)
                {
                    return StatusCode(500, new SearchResponse
                    {
                        AgentId = agent.Id,
                        Query = query,
                        Success = false,
                        Error = result.Error ?? "Unknown tool error"
                    });
                }

                // Persist search in memory
                agent.Memory.AddMemory($"Search performed: {query}", MemoryType.Action, 0.6);
                agent.Memory.AddMemory($"Search results captured for '{query}'", MemoryType.Result, 0.7);

                return Ok(new SearchResponse
                {
                    AgentId = agent.Id,
                    Query = query,
                    Success = true,
                    Results = result.Data.TryGetValue("results", out var r) && r is IEnumerable<object> list
                        ? list.Select(o => o.ToString() ?? string.Empty).ToList()
                        : (result.Result?.Split("\n\n").ToList() ?? new List<string>()),
                    Raw = result.Result
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new SearchResponse
                {
                    AgentId = agent.Id,
                    Query = query,
                    Success = false,
                    Error = ex.Message
                });
            }
        }

        // NEW: Memory search endpoint
        [HttpGet("{agentId}/memory/search")]
        public ActionResult<List<MemoryInfo>> SearchAgentMemory(string agentId, [FromQuery] string query, [FromQuery] int max = 10)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return BadRequest("Query is required");
            }

            var agent = _agentManager.GetAgent(agentId);
            if (agent == null)
            {
                return NotFound($"Agent with ID {agentId} not found");
            }

            var matches = agent.Memory.SearchMemories(query, max);
            var memoryInfos = matches.Select(m => new MemoryInfo
            {
                Id = m.Id,
                Content = m.Content,
                Type = m.Type.ToString(),
                Importance = m.Importance,
                Timestamp = m.Timestamp,
                AccessCount = m.AccessCount
            }).ToList();

            return Ok(memoryInfos);
        }
    }

    // DTOs
    public class AgentInfo
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public string State { get; set; } = string.Empty;
        public List<string> Goals { get; set; } = new();
        public int MemoryCount { get; set; }
    }

    public class CreateAgentRequest
    {
        public string Name { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
    }

    public class ChatRequest
    {
        public string Message { get; set; } = string.Empty;
    }

    public class ChatResponse
    {
        public string AgentId { get; set; } = string.Empty;
        public string AgentName { get; set; } = string.Empty;
        public string Response { get; set; } = string.Empty;
        public DateTime Timestamp { get; set; }
    }

    public class MemoryInfo
    {
        public string Id { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public double Importance { get; set; }
        public DateTime Timestamp { get; set; }
        public int AccessCount { get; set; }
    }

    public class AddGoalRequest
    {
        public string Goal { get; set; } = string.Empty;
    }

    public class CoordinationRequest
    {
        public string Task { get; set; } = string.Empty;
        public List<string> AgentIds { get; set; } = new();
    }

    public class CoordinationResponse
    {
        public string Task { get; set; } = string.Empty;
        public string Result { get; set; } = string.Empty;
        public List<string> AgentIds { get; set; } = new();
        public DateTime Timestamp { get; set; }
    }

    public class SearchResponse
    {
        public string AgentId { get; set; } = string.Empty;
        public string Query { get; set; } = string.Empty;
        public bool Success { get; set; }
        public List<string> Results { get; set; } = new();
        public string? Raw { get; set; }
        public string? Error { get; set; }
    }
}
