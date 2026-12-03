using System.ClientModel;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OpenAI;

namespace ClaimsDesk.Documents.Api.Ai;

public sealed class AiOptions
{
    public const string Section = "Ai";
    public string Endpoint { get; set; } = "https://generativelanguage.googleapis.com/v1beta/openai/";
    public string Model { get; set; } = "gemini-3.1-flash-lite";
    public string ApiKey { get; set; } = "";
    public double ReviewThreshold { get; set; } = 0.85;
    public int TimeoutSeconds { get; set; } = 30;
    public int MaxDocumentsPerDay { get; set; } = 100;   // protects the free-tier quota on the public demo
}

public static class AiSetup
{
    public static IServiceCollection AddClaimsDeskAi(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<AiOptions>(config.GetSection(AiOptions.Section));
        services.AddSingleton<IChatClient>(sp =>
        {
            var ai = sp.GetRequiredService<IOptions<AiOptions>>().Value;
            if (string.IsNullOrWhiteSpace(ai.ApiKey)) throw new InvalidOperationException("Ai:ApiKey is missing.");
            var client = new OpenAIClient(new ApiKeyCredential(ai.ApiKey), new OpenAIClientOptions { Endpoint = new Uri(ai.Endpoint) });
            return client.GetChatClient(ai.Model).AsIChatClient();
        });
        return services;
    }
}