using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SocialWorker.AgentCore.Llm;
using SocialWorker.AgentCore.Loop;
using SocialWorker.AgentCore.Streaming;
using SocialWorker.AgentCore.Tools;
using SocialWorker.BackgroundTasks.Extensions;
using SocialWorker.Mcp.Abstractions;
using SocialWorker.Mcp.Endpoints;
using SocialWorker.Mcp.Services;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Features.Agent;
using SocialWorker.VideoApi.Features.Agent.Tools;
using SocialWorker.VideoApi.Features.Assets;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Features.Endpoints;
using SocialWorker.VideoApi.Features.MediaPipeline;
using SocialWorker.VideoApi.Features.Metadata;
using SocialWorker.VideoApi.Features.Projects;
using SocialWorker.VideoApi.Features.Uploads;
using SocialWorker.VideoApi.Infrastructure;
using SocialWorker.VisualClients.CodeImages;
using SocialWorker.VisualClients.Extensions;

var builder = WebApplication.CreateBuilder(args);

var localConfigPath = Path.Combine(builder.Environment.ContentRootPath, "config", "appsettings.json");
if (File.Exists(localConfigPath))
{
    builder.Configuration.AddJsonFile(localConfigPath, optional: true, reloadOnChange: true);
}

var mountedConfigPath = "/app/config/appsettings.json";
if (File.Exists(mountedConfigPath))
{
    builder.Configuration.AddJsonFile(mountedConfigPath, optional: true, reloadOnChange: true);
}

builder.Configuration.AddEnvironmentVariables();

builder.Services.Configure<VideoStudioOptions>(builder.Configuration.GetSection(VideoStudioOptions.SectionName));
builder.Services.Configure<LlmOptions>(builder.Configuration.GetSection("LLM"));
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? "Host=localhost;Database=socialworker;Username=postgres;Password=postgres";

builder.Services.AddDbContext<VideoStudioDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddPostgresBackgroundTasks<VideoStudioDbContext>(tasks =>
{
    tasks.AddHandler<VideoIngestTaskHandler>(VideoIngestTaskHandler.TaskTypeName, TimeSpan.FromMinutes(30));
    tasks.AddHandler<VideoRenderTaskHandler>(VideoRenderTaskHandler.TaskTypeName, TimeSpan.FromMinutes(60));
    tasks.AddDefaultWorker("worker-video", VideoIngestTaskHandler.TaskTypeName, VideoRenderTaskHandler.TaskTypeName);
});

var studioOptions = builder.Configuration.GetSection(VideoStudioOptions.SectionName).Get<VideoStudioOptions>() ?? new VideoStudioOptions();

builder.Services.AddHttpClient<IVideoEngineClient, VideoEngineClient>(client =>
{
    client.BaseAddress = new Uri(studioOptions.VideoEngineBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(Math.Max(30, studioOptions.VideoEngineTimeoutSeconds));
});

builder.Services.AddHttpClient<ITranscriberClient, TranscriberClient>(client =>
{
    client.BaseAddress = new Uri(studioOptions.TranscriberBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(Math.Max(30, studioOptions.TranscriberTimeoutSeconds));
});

builder.Services.AddImageEngineClient(builder.Configuration);
builder.Services.AddMotionEngineClient(builder.Configuration);
builder.Services.AddChartDatasources();
builder.Services.AddOpenRouterImageClient();
builder.Services.AddWebSearch(builder.Configuration);
builder.Services.AddLinkPreviewFetcher();
builder.Services.AddSingleton<CodeImageRenderer>();
builder.Services.AddHttpClient("VideoImageImport", client =>
{
    client.Timeout = TimeSpan.FromSeconds(20);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("SocialWorkerVideoStudio/1.0");
});

builder.Services.AddHttpClient<ILlmProviderAdapter, OpenAiProviderAdapter>(client =>
{
    client.Timeout = TimeSpan.FromMinutes(10);
});

builder.Services.AddSingleton<ISignedMediaUrlService, SignedMediaUrlService>();
builder.Services.AddSingleton<IVideoBaselineEdlBuilder, VideoBaselineEdlBuilder>();
builder.Services.AddSingleton<IVideoCaptionBuilder, VideoCaptionBuilder>();
builder.Services.AddSingleton<IVideoEdlValidator, VideoEdlValidator>();
builder.Services.AddSingleton<IVideoVersionEdlDeriver, VideoVersionEdlDeriver>();
builder.Services.AddScoped<IVideoUploadService, VideoUploadService>();
builder.Services.AddScoped<IVideoPackageBuilder, VideoPackageBuilder>();
builder.Services.AddScoped<IVideoVersionService, VideoVersionService>();
builder.Services.AddScoped<IVideoProjectService, VideoProjectService>();
builder.Services.AddScoped<IVideoLlmCredentialsResolver, VideoLlmCredentialsResolver>();
builder.Services.AddScoped<IVideoMetadataGenerator, VideoMetadataGenerator>();
builder.Services.AddScoped<IVideoVisualAssetService, VideoVisualAssetService>();
builder.Services.AddScoped<ChatStreamWriter>();
builder.Services.AddScoped<AgentToolExecutor>();
builder.Services.AddScoped<AgentToolLoopRunner>();
builder.Services.AddScoped<IAgentTool, GetVideoStateTool>();
builder.Services.AddScoped<IAgentTool, UpdateVideoEdlTool>();
builder.Services.AddScoped<IAgentTool, AskUserQuestionsTool>();
builder.Services.AddScoped<IAgentTool, GenerateVideoChartTool>();
builder.Services.AddScoped<IAgentTool, GenerateVideoDiagramTool>();
builder.Services.AddScoped<IAgentTool, GenerateVideoImageTool>();
builder.Services.AddScoped<IAgentTool, ListVideoTemplatesTool>();
builder.Services.AddScoped<IAgentTool, RenderVideoTemplateTool>();
builder.Services.AddScoped<IAgentTool, ProposeRenderTool>();
builder.Services.AddScoped<IAgentTool, VideoWebSearchTool>();
builder.Services.AddScoped<IAgentTool, SearchVideoImagesTool>();
builder.Services.AddScoped<IAgentTool, ImportVideoImageFromUrlTool>();
builder.Services.AddScoped<IAgentTool, RenderVideoCodeBlockTool>();
builder.Services.AddScoped<IAgentTool, ViewVideoAssetTool>();
builder.Services.AddScoped<IAgentTool, DeleteVideoAssetTool>();
builder.Services.AddScoped<IAgentTool, ListVideoRevisionsTool>();
builder.Services.AddScoped<IAgentTool, RestoreVideoRevisionTool>();
builder.Services.AddScoped<IAgentTool, ConfigureCaptionsTool>();
builder.Services.AddScoped<IAgentTool, ManageTextOverlaysTool>();
builder.Services.AddScoped<IAgentTool, RenderVideoLinkCardTool>();
builder.Services.AddScoped<IAgentTool, ListMotionPresetsTool>();
builder.Services.AddScoped<IAgentTool, GenerateMotionGraphicTool>();
builder.Services.AddScoped<IAgentTool, ListVideoVersionsTool>();
builder.Services.AddScoped<IAgentTool, CreateVideoVersionTool>();
builder.Services.AddScoped<IAgentTool, UpdateVideoVersionTool>();
builder.Services.AddScoped<IAgentTool, UpdateVideoMetadataTool>();
builder.Services.AddScoped<IAgentTool, DeleteVideoVersionTool>();
builder.Services.AddScoped<IVideoAgentService, VideoAgentService>();
builder.Services.AddHostedService<UploadStaleSessionCleanupService>();

var mcpOptions = new McpServerOptions
{
    ServerName = "SocialWorker.VideoStudio",
    ServerVersion = "1.0.0",
    RoutePrefixes = ["/api/videos/mcp"],
    UserIdResolver = principal => principal.TryGetUserId(out var id) ? id : null
};
builder.Services.AddSingleton(mcpOptions);
builder.Services.AddSingleton<McpSessionManager>();
builder.Services.AddScoped<IMcpToolProvider, AgentToolMcpAdapter>();
builder.Services.AddScoped<McpServer>();

var jwtSecret = builder.Configuration["Auth:JwtSecret"];
if (string.IsNullOrWhiteSpace(jwtSecret))
{
    jwtSecret = "social_worker_super_secret_jwt_key_that_is_long_enough_for_security";
}

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret))
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
    });
});

var app = builder.Build();

Directory.CreateDirectory(studioOptions.VideosRootPath);
Directory.CreateDirectory(studioOptions.TranscriptsRootPath);

VideoStudioMigrator.ApplyMigrations(connectionString, app.Logger);

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapVideoStudioEndpoints();
app.MapMcpServer(mcpOptions);

app.Run();

public partial class Program;
