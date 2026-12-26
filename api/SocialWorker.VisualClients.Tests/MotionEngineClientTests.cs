using System.Net;
using System.Text;
using System.Text.Json;
using SocialWorker.VisualClients.MotionEngine;

namespace SocialWorker.VisualClients.Tests;

public sealed class MotionEngineClientTests
{
    [Fact]
    public async Task ListPresetsAndRenderPreset_SerializeAndDeserializeExpectedPayloads()
    {
        string? capturedRenderBody = null;
        var handler = new StubHttpMessageHandler(async (req, ct) =>
        {
            if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/presets")
            {
                return JsonResponse("""
                [
                  {
                    "id": "lower_third",
                    "name": "Animated Lower Third",
                    "description": "Speaker banner",
                    "defaultDurationSeconds": 4.5,
                    "recommendedLayout": "fullscreen_transparent",
                    "fields": [
                      { "name": "title", "label": "Title", "type": "text", "required": true }
                    ]
                  }
                ]
                """);
            }

            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/render/preset")
            {
                capturedRenderBody = await req.Content!.ReadAsStringAsync(ct);
                return JsonResponse("""
                {
                  "outputPath": "projects/p1/assets/m1.webm",
                  "posterPath": "projects/p1/assets/m1_poster.png",
                  "width": 1920,
                  "height": 1080,
                  "durationSeconds": 4.5,
                  "mimeType": "video/webm"
                }
                """);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://motion-engine:8000") };
        var client = new MotionEngineClient(http);

        var presets = await client.ListPresetsAsync();
        Assert.Single(presets);
        Assert.Equal("lower_third", presets[0].Id);
        Assert.Equal("fullscreen_transparent", presets[0].RecommendedLayout);

        var result = await client.RenderPresetAsync(new RenderMotionPresetRequest(
            "lower_third",
            "16:9",
            4.5,
            30,
            "dark",
            "#38bdf8",
            new Dictionary<string, JsonElement>
            {
                ["title"] = JsonSerializer.SerializeToElement("Jane Doe")
            },
            "projects/p1/assets/m1.webm",
            "projects/p1/assets/m1_poster.png"));

        Assert.Equal("video/webm", result.MimeType);
        Assert.Equal(4.5, result.DurationSeconds);
        Assert.Equal("projects/p1/assets/m1_poster.png", result.PosterPath);
        Assert.Contains("lower_third", capturedRenderBody);
        Assert.Contains("Jane Doe", capturedRenderBody);
    }

    private static HttpResponseMessage JsonResponse(string json)
        => new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => handler(request, cancellationToken);
    }
}
