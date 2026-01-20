using OpenAI.Chat;
using Azure;
using Azure.AI.OpenAI;
using AgenticAI.Src.Agents;
using AgenticAI.Src.Core;
using AgenticAI.Src.Models;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

const string endpoint = "https://pstestopenaidply-5bstvfiafxjky.openai.azure.com/";
const string deploymentName = "pstestopenaidply-5bstvfiafxjky"; // Change this to your actual model deployment name
const string apiKey = "8202d186e5a84d4eb470b228f69545f7"; // Replace with your real key.

var azureClient = new AzureOpenAIClient(new Uri(endpoint), new AzureKeyCredential(apiKey));
ChatClient chatClient = azureClient.GetChatClient(deploymentName);

// Register services
builder.Services.AddSingleton(chatClient);
builder.Services.AddSingleton<AgentManager>();

var app = builder.Build();

// Configure the HTTP request pipeline
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Serve static files (HTML, CSS, JS)
app.UseStaticFiles();

app.UseHttpsRedirection();
app.UseAuthorization();

// Map API controllers BEFORE fallback so API endpoints are not swallowed
app.MapControllers();

// Fallback to index.html for client-side routes (after API routes)
app.MapFallbackToFile("index.html");

// Demo the AgenticAI system (optional - comment out if you only want web UI)
// await RunAgenticAIDemo(chatClient);

app.Run();

/*
// Optional console demo function (commented out since we're using web UI now)
static async Task RunAgenticAIDemo(ChatClient chatClient)
{
    Console.WriteLine("🤖 Welcome to AgenticAI - Autonomous Agents with Memory and Tools!");
    Console.WriteLine("==================================================================");
    
    // Create agent manager
    var agentManager = new AgentManager(chatClient);
    
    // Create specialized agents
    var researchAgent = agentManager.CreateAgent("Dr. Research", "Research Specialist");
    var plannerAgent = agentManager.CreateAgent("Agent Planner", "Task Planning Specialist");
    var calculatorAgent = agentManager.CreateAgent("MathBot", "Mathematical Problem Solver");
    
    Console.WriteLine($"✅ Created agents:");
    Console.WriteLine($"   - {researchAgent.Name} ({researchAgent.Role})");
    Console.WriteLine($"   - {plannerAgent.Name} ({plannerAgent.Role})");
    Console.WriteLine($"   - {calculatorAgent.Name} ({calculatorAgent.Role})");
    
    // Demo scenarios
    var scenarios = new[]
    {
        new { Agent = researchAgent, Task = "Research the best travel destinations in Europe for 2024 and create a comprehensive guide" },
        new { Agent = calculatorAgent, Task = "Calculate the total cost of a trip to Paris for 5 days including flights ($800), accommodation ($150/night), food ($60/day), and activities ($200 total)" },
        new { Agent = plannerAgent, Task = "Create a detailed 3-day itinerary for visiting Tokyo, including must-see attractions, restaurants, and transportation" }
    };
    
    foreach (var scenario in scenarios)
    {
        Console.WriteLine($"\n🎯 Task for {scenario.Agent.Name}:");
        Console.WriteLine($"   {scenario.Task}");
        Console.WriteLine($"\n⚡ Agent {scenario.Agent.Name} is working...");
        
        try
        {
            var result = await scenario.Agent.ProcessInputAsync(scenario.Task);
            Console.WriteLine($"\n✅ Result from {scenario.Agent.Name}:");
            Console.WriteLine($"   {result}");
            
            // Show agent's memory development
            var recentMemories = scenario.Agent.Memory.GetRecentMemories(3);
            Console.WriteLine($"\n🧠 Recent memories for {scenario.Agent.Name}:");
            foreach (var memory in recentMemories)
            {
                Console.WriteLine($"   [{memory.Type}] {memory.Content.Substring(0, Math.Min(memory.Content.Length, 80))}...");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Error: {ex.Message}");
        }
        
        Console.WriteLine("\n" + new string('-', 80));
    }
    
    // Interactive mode
    Console.WriteLine("\n🎮 Interactive Mode - Chat with your agents!");
    Console.WriteLine("Commands:");
    Console.WriteLine("  - Type 'exit' to quit");
    Console.WriteLine("  - Type 'agents' to list all agents");
    Console.WriteLine("  - Type 'memory <agent_name>' to see agent memory");
    Console.WriteLine("  - Type any message to interact with Dr. Research");
    
    while (true)
    {
        Console.Write("\n👤 You: ");
        var input = Console.ReadLine();
        
        if (string.IsNullOrEmpty(input) || input.ToLower() == "exit")
        {
            break;
        }
        
        if (input.ToLower() == "agents")
        {
            var agents = agentManager.GetAllAgents();
            Console.WriteLine("🤖 Available agents:");
            foreach (var agent in agents)
            {
                Console.WriteLine($"   - {agent.Name} ({agent.Role}) - State: {agent.State}");
            }
            continue;
        }
        
        if (input.ToLower().StartsWith("memory "))
        {
            var agentName = input.Substring(7).Trim();
            var agent = agentManager.GetAllAgents().FirstOrDefault(a => 
                a.Name.Contains(agentName, StringComparison.OrdinalIgnoreCase));
            
            if (agent != null)
            {
                var memories = agent.Memory.GetRecentMemories(5);
                Console.WriteLine($"🧠 Recent memories for {agent.Name}:");
                foreach (var memory in memories)
                {
                    Console.WriteLine($"   [{memory.Type}] {memory.Content}");
                }
            }
            else
            {
                Console.WriteLine($"❌ Agent '{agentName}' not found");
            }
            continue;
        }
        
        try
        {
            Console.WriteLine("🤖 Dr. Research is thinking...");
            var response = await researchAgent.ProcessInputAsync(input);
            Console.WriteLine($"🤖 Dr. Research: {response}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Error: {ex.Message}");
        }
    }
    
    Console.WriteLine("\n👋 Thank you for using AgenticAI!");
}
*/