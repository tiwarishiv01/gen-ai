using System.Text.Json;

namespace AgenticAI.Src.Models
{
    public class AgentMemory
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        public string Content { get; set; } = string.Empty;
        public MemoryType Type { get; set; }
        public Dictionary<string, object> Metadata { get; set; } = new();
        public double Importance { get; set; } = 0.5; // 0-1 scale
        public int AccessCount { get; set; } = 0;
        public DateTime LastAccessed { get; set; } = DateTime.UtcNow;
    }

    public enum MemoryType
    {
        Observation,
        Thought,
        Action,
        Result,
        Goal,
        Plan
    }

    public class MemoryStore
    {
        private readonly List<AgentMemory> _memories = new();
        private readonly int _maxMemories;

        public MemoryStore(int maxMemories = 1000)
        {
            _maxMemories = maxMemories;
        }

        public void AddMemory(string content, MemoryType type, double importance = 0.5, Dictionary<string, object>? metadata = null)
        {
            var memory = new AgentMemory
            {
                Content = content,
                Type = type,
                Importance = importance,
                Metadata = metadata ?? new Dictionary<string, object>()
            };

            _memories.Add(memory);

            // Clean up old memories if we exceed the limit
            if (_memories.Count > _maxMemories)
            {
                CleanupMemories();
            }
        }

        public List<AgentMemory> GetRecentMemories(int count = 10)
        {
            return _memories
                .OrderByDescending(m => m.Timestamp)
                .Take(count)
                .ToList();
        }

        public List<AgentMemory> GetImportantMemories(double minImportance = 0.7, int maxCount = 20)
        {
            return _memories
                .Where(m => m.Importance >= minImportance)
                .OrderByDescending(m => m.Importance)
                .ThenByDescending(m => m.Timestamp)
                .Take(maxCount)
                .ToList();
        }

        public List<AgentMemory> SearchMemories(string query, int maxResults = 10)
        {
            return _memories
                .Where(m => m.Content.Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(m => m.Importance)
                .ThenByDescending(m => m.Timestamp)
                .Take(maxResults)
                .ToList();
        }

        private void CleanupMemories()
        {
            // Remove least important and oldest memories
            var toRemove = _memories
                .OrderBy(m => m.Importance)
                .ThenBy(m => m.LastAccessed)
                .Take(_memories.Count - (_maxMemories * 9 / 10)) // Keep 90% of max
                .ToList();

            foreach (var memory in toRemove)
            {
                _memories.Remove(memory);
            }
        }

        public void UpdateMemoryImportance(string memoryId, double newImportance)
        {
            var memory = _memories.FirstOrDefault(m => m.Id == memoryId);
            if (memory != null)
            {
                memory.Importance = newImportance;
                memory.LastAccessed = DateTime.UtcNow;
                memory.AccessCount++;
            }
        }

        public string GetMemoryContext(int recentCount = 5, double importanceThreshold = 0.6)
        {
            var recentMemories = GetRecentMemories(recentCount);
            var importantMemories = GetImportantMemories(importanceThreshold, 10);
            
            var allMemories = recentMemories.Union(importantMemories).Distinct().ToList();
            
            return string.Join("\n", allMemories.Select(m => 
                $"[{m.Type}] {m.Content} (Importance: {m.Importance:F2})"));
        }
    }
}
