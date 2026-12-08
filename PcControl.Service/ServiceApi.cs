using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using PcControl.Core;

namespace PcControl.Service;

public static class ServiceApi
{
    public static void MapServiceApi(this WebApplication app, ServiceOptions options)
    {
        app.MapGet("/api/v1/monitor", async (HttpContext context, IMonitorController controller) =>
        {
            if (!IsAuthorized(context, options.ApiToken)) return Results.Unauthorized();
            try { return Results.Ok(await controller.GetStatusAsync(context.RequestAborted)); }
            catch (InvalidOperationException error)
            {
                return Results.Json(new { error = "monitor_unavailable", message = error.Message }, statusCode: 503);
            }
        });
        app.MapPut("/api/v1/monitor", async (HttpContext context, SetMonitorRequest request, IMonitorController controller) =>
        {
            if (!IsAuthorized(context, options.ApiToken)) return Results.Unauthorized();
            if (request.IsEnabled is not { } enabled) return Results.BadRequest(new { error = "isEnabled is required." });
            var result = await controller.SetEnabledAsync(enabled, context.RequestAborted);
            return Results.Json(result, statusCode: result.Accepted ? 200 : result.Error == "agent_unavailable" ? 503 : 409);
        });
        app.MapGet("/api/v1/system/shutdown", (HttpContext context, ShutdownScheduleState state) =>
            IsAuthorized(context, options.ApiToken) ? Results.Ok(state.Status) : Results.Unauthorized());
        app.MapGet("/api/v1/media", async (HttpContext context, IMediaController controller) =>
        {
            if (!IsAuthorized(context, options.ApiToken)) return Results.Unauthorized();
            try { return Results.Ok(await controller.GetStatusAsync(context.RequestAborted)); }
            catch (InvalidOperationException exception)
            {
                return Results.Json(new { error = "agent_unavailable", message = exception.Message }, statusCode: 503);
            }
        });

        app.MapPost("/api/v1/media/command", async (HttpContext context, MediaCommandRequest request, IMediaController controller) =>
        {
            if (!IsAuthorized(context, options.ApiToken)) return Results.Unauthorized();
            var result = await controller.SendAsync(MediaCommands.Normalize(request.Command, request.Seconds), context.RequestAborted);
            var code = result.Accepted ? 200 : result.Error switch
            {
                "invalid_command" => 400,
                "agent_unavailable" => 503,
                _ => 409
            };
            return Results.Json(result, statusCode: code);
        });

        app.MapGet("/api/v1/status", (HttpContext context, IComputerStatusProvider provider) =>
        {
            if (!IsAuthorized(context, options.ApiToken))
            {
                return Results.Unauthorized();
            }

            return Results.Ok(provider.GetStatus());
        });

        app.MapGet("/api/v1/audio", (HttpContext context, IAudioController controller) =>
        {
            if (!IsAuthorized(context, options.ApiToken))
            {
                return Results.Unauthorized();
            }

            return Results.Ok(controller.GetStatus());
        });

        app.MapPut("/api/v1/audio/volume", (HttpContext context, SetVolumeRequest request, IAudioController controller) =>
        {
            if (!IsAuthorized(context, options.ApiToken))
            {
                return Results.Unauthorized();
            }

            try
            {
                controller.SetVolume(request.VolumePercent);
                return Results.Ok(controller.GetStatus());
            }
            catch (ArgumentOutOfRangeException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
            catch (InvalidOperationException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
        });

        app.MapPut("/api/v1/audio/mute", (HttpContext context, SetMuteRequest request, IAudioController controller) =>
        {
            if (!IsAuthorized(context, options.ApiToken))
            {
                return Results.Unauthorized();
            }

            controller.SetMute(request.IsMuted);
            return Results.Ok(controller.GetStatus());
        });

        app.MapPut("/api/v1/audio/device", (HttpContext context, SetAudioDeviceRequest request, IAudioController controller) =>
        {
            if (!IsAuthorized(context, options.ApiToken))
            {
                return Results.Unauthorized();
            }

            var device = controller.GetStatus().Devices.FirstOrDefault(item =>
                string.Equals(item.Alias, request.Alias, StringComparison.OrdinalIgnoreCase));
            if (device is null)
            {
                return Results.NotFound(new { error = $"Audio alias '{request.Alias}' was not found." });
            }

            try
            {
                controller.SetDefaultDevice(device.Id);
                return Results.Ok(controller.GetStatus());
            }
            catch (InvalidOperationException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
        });

        app.MapPost("/api/v1/system/shutdown", async (HttpContext context, ShutdownRequest request, IShutdownController controller) =>
        {
            if (!IsAuthorized(context, options.ApiToken))
            {
                return Results.Unauthorized();
            }

            var result = await controller.RequestAsync(request.DelaySeconds, request.Confirm);
            return result.Accepted
                ? Results.Accepted("/api/v1/system/shutdown", result)
                : Results.BadRequest(result);
        });

        app.MapPost("/api/v1/system/shutdown/cancel", async (HttpContext context, IShutdownController controller) =>
        {
            if (!IsAuthorized(context, options.ApiToken))
            {
                return Results.Unauthorized();
            }

            var result = await controller.CancelAsync();
            return result.Accepted ? Results.Ok(result) : Results.NotFound(result);
        });
    }

    private static bool IsAuthorized(HttpContext context, string expectedToken)
    {
        if (string.IsNullOrWhiteSpace(expectedToken) ||
            !context.Request.Headers.TryGetValue("Authorization", out var header))
        {
            return false;
        }

        const string prefix = "Bearer ";
        var suppliedToken = header.ToString();
        if (!suppliedToken.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var suppliedBytes = Encoding.UTF8.GetBytes(suppliedToken[prefix.Length..]);
        var expectedBytes = Encoding.UTF8.GetBytes(expectedToken);
        return CryptographicOperations.FixedTimeEquals(suppliedBytes, expectedBytes);
    }
}
