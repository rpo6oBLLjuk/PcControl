using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using PcControl.Core;

namespace PcControl.Service;

public static partial class AliceSkill
{
    private const int MaximumSeekSeconds = 100;
    private const int MaximumShutdownMinutes = 1440;

    public static void MapAliceSkill(this WebApplication app, ServiceOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.AliceWebhookSecret)) return;

        app.MapPost("/api/v1/alice/{secret}", async (HttpContext context, string secret,
            IMediaController media, IAudioController audio, IMonitorController monitor,
            IShutdownController shutdown) =>
        {
            if (!SecretMatches(secret, options.AliceWebhookSecret)) return Results.Unauthorized();
            using var document = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
            var root = document.RootElement;
            var command = ReadString(root, "request", "command")?.Trim() ?? "";
            var isNew = ReadBoolean(root, "session", "new");
            var awaitingShutdownConfirmation = ReadBoolean(root, "state", "session", "confirm_shutdown");
            var response = await HandleAsync(command, isNew, awaitingShutdownConfirmation, media, audio, monitor, shutdown, context.RequestAborted);
            object sessionState = response.AwaitingShutdownConfirmation ? new { confirm_shutdown = true } : new { };
            return Results.Json(new
            {
                version = ReadString(root, "version") ?? "1.0",
                response = new { text = response.Text, end_session = response.EndSession },
                session_state = sessionState
            });
        });
    }

    internal static async Task<SkillResponse> HandleAsync(string command, bool isNew, bool confirmingShutdown,
        IMediaController media, IAudioController audio, IMonitorController monitor,
        IShutdownController shutdown, CancellationToken cancellationToken)
    {
        var text = Normalize(command);
        if (isNew && text.Length == 0) return new("Готова управлять компьютером. Что сделать?", false);
        if (text.Length == 0) return new("Слушаю. Назовите команду для компьютера.", false);

        if (confirmingShutdown)
        {
            if (IsReply(text, "да", "подтверждаю", "подтвердить", "выключай"))
                return new((await shutdown.RequestAsync(60, true, cancellationToken)).Message, false);
            if (IsReply(text, "нет", "отмена", "не надо", "отменить"))
                return new("Хорошо, выключение отменено.", false);
            return new("Скажите «да» для подтверждения выключения через минуту или «нет» для отмены.", false, true);
        }

        if (IsReply(text, "выход", "закончить", "хватит", "пока", "выйти", "закончить диалог")) return new("Завершаю управление компьютером.", true);

        if (ContainsAny(text, "отмени выключение", "отмена выключения", "отмени завершение работы", "отмени таймер"))
        {
            var result = await shutdown.CancelAsync(cancellationToken);
            return new(result.Message, false);
        }

        if (ContainsAny(text, "выключи компьютер", "выключи пк", "заверши работу"))
        {
            var minutes = FindNumber(text);
            if (minutes is > 0 and <= MaximumShutdownMinutes)
            {
                var scheduled = await shutdown.RequestAsync(checked(minutes.Value * 60), true, cancellationToken);
                return new(scheduled.Message, false);
            }
            return new("Подтвердите выключение компьютера через минуту: скажите «да» или «нет».", false, true);
        }

        if (ContainsAny(text, "монитор"))
        {
            if (ContainsAny(text, "выключи", "отключи", "погаси")) return new((await monitor.SetEnabledAsync(false, cancellationToken)).Message, false);
            if (ContainsAny(text, "включи", "зажги")) return new((await monitor.SetEnabledAsync(true, cancellationToken)).Message, false);
        }

        if (ContainsAny(text, "колонки", "динамики", "наушники"))
        {
            var status = audio.GetStatus();
            var alias = ContainsAny(text, "наушники") ? "headphones" : "speakers";
            var device = status.Devices.FirstOrDefault(item => string.Equals(item.Alias, alias, StringComparison.OrdinalIgnoreCase));
            if (device is null) return new(alias == "headphones" ? "Не нашла настроенные наушники." : "Не нашла настроенные колонки.", false);
            try { audio.SetDefaultDevice(device.Id); return new(alias == "headphones" ? "Переключила звук на наушники." : "Переключила звук на колонки.", false); }
            catch (InvalidOperationException error) { return new(error.Message, false); }
        }

        var volume = ParseVolume(text, audio.GetStatus().VolumePercent);
        if (volume is { } targetVolume)
        {
            try { audio.SetVolume(targetVolume); return new($"Громкость {targetVolume} процентов.", false); }
            catch (ArgumentOutOfRangeException) { return new("Громкость должна быть от нуля до ста процентов.", false); }
        }

        if (ContainsAny(text, "выключи звук", "без звука", "заглуши")) { audio.SetMute(true); return new("Звук выключен.", false); }
        if (ContainsAny(text, "включи звук", "со звуком", "сними беззвучный")) { audio.SetMute(false); return new("Звук включён.", false); }

        if (ContainsAny(text, "пауза", "приостанови", "останови видео")) return Media(await media.SendAsync(MediaCommands.Pause, cancellationToken));
        if (ContainsAny(text, "продолжи", "возобнови", "воспроизводи", "играй")) return Media(await media.SendAsync(MediaCommands.Play, cancellationToken));
        if (ContainsAny(text, "следующ", "дальше", "следующий трек", "следующая серия")) return Media(await media.SendAsync(MediaCommands.EpisodeNext, cancellationToken));
        if (ContainsAny(text, "предыдущ", "прошл", "назад серия")) return Media(await media.SendAsync(MediaCommands.EpisodePrevious, cancellationToken));

        var seek = ParseSeek(text);
        if (seek is { } value)
        {
            if (value.Seconds is < 1 or > MaximumSeekSeconds) return new("Перемотка поддерживается от одной до ста секунд.", false);
            return Media(await media.SendAsync($"{value.Direction}-{value.Seconds}", cancellationToken));
        }

        return new("Не поняла команду. Можно попросить паузу, продолжение, перемотку до ста секунд, громкость, колонки, наушники, монитор или выключение компьютера.", false);
    }

    private static SkillResponse Media(MediaCommandResult result) => new(result.Message, false);
    private static string Normalize(string value) => Regex.Replace(value.ToLowerInvariant().Replace('ё', 'е'), @"[^\p{L}\p{Nd}\s]", " ").Trim();
    private static bool ContainsAny(string text, params string[] values) => values.Any(text.Contains);
    private static bool IsReply(string text, params string[] values) => values.Any(value =>
        text == value || text.StartsWith(value + " ", StringComparison.Ordinal) || text.EndsWith(" " + value, StringComparison.Ordinal));

    private static (string Direction, int Seconds)? ParseSeek(string text)
    {
        var direction = ContainsAny(text, "назад", "обратно", "отмотай", "откати") ? MediaCommands.Backward :
            ContainsAny(text, "вперед", "перемотай", "промотай") ? MediaCommands.Forward : null;
        if (direction is null) return null;
        var amount = FindNumber(text);
        if (amount is null && ContainsAny(text, "минуту", "минута", "минут")) amount = 1;
        if (amount is null && ContainsAny(text, "полминуты", "пол минуты")) return (direction, 30);
        if (amount is null) return (direction, 30);
        if (ContainsAny(text, "минут")) amount *= 60;
        return (direction, amount.Value);
    }

    private static int? ParseVolume(string text, int current)
    {
        if (!ContainsAny(text, "громкость", "громче", "тише", "прибавь звук", "убавь звук")) return null;
        var number = FindNumber(text);
        if (number is null && ContainsAny(text, "громче", "увеличь", "прибавь")) number = 5;
        if (number is null && ContainsAny(text, "тише", "уменьши", "убавь")) number = 5;
        if (number is null) return null;
        if (ContainsAny(text, "громкость", "проц", "на", "до"))
        {
            if (ContainsAny(text, "громче", "увеличь", "прибавь")) return Math.Clamp(current + number.Value, 0, 100);
            if (ContainsAny(text, "тише", "уменьши", "убавь")) return Math.Clamp(current - number.Value, 0, 100);
            return number;
        }
        if (ContainsAny(text, "громче", "увеличь", "прибавь")) return Math.Clamp(current + number.Value, 0, 100);
        if (ContainsAny(text, "тише", "уменьши", "убавь")) return Math.Clamp(current - number.Value, 0, 100);
        return number;
    }

    private static int? FindNumber(string text)
    {
        var digit = Regex.Match(text, @"\d+");
        if (digit.Success && int.TryParse(digit.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)) return parsed;
        var words = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["ноль"] = 0, ["один"] = 1, ["одна"] = 1, ["одну"] = 1, ["пару"] = 2, ["два"] = 2, ["две"] = 2,
            ["три"] = 3, ["четыре"] = 4, ["пять"] = 5, ["шесть"] = 6, ["семь"] = 7, ["восемь"] = 8,
            ["девять"] = 9, ["десять"] = 10, ["пятнадцать"] = 15, ["двадцать"] = 20, ["тридцать"] = 30,
            ["сорок"] = 40, ["пятьдесят"] = 50, ["шестьдесят"] = 60, ["семьдесят"] = 70, ["восемьдесят"] = 80, ["девяносто"] = 90
        };
        var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var index = 0; index < tokens.Length; index++)
        {
            if (words.TryGetValue(tokens[index], out var value))
            {
                if (value >= 20 && index + 1 < tokens.Length && words.TryGetValue(tokens[index + 1], out var ones) && ones is > 0 and < 10)
                    return value + ones;
                return value;
            }
        }
        return null;
    }

    private static string? ReadString(JsonElement root, params string[] path)
    {
        foreach (var segment in path)
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty(segment, out var child)) root = child;
            else return null;
        return root.ValueKind == JsonValueKind.String ? root.GetString() : null;
    }

    private static bool ReadBoolean(JsonElement root, params string[] path)
    {
        foreach (var segment in path)
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty(segment, out var child)) root = child;
            else return false;
        return root.ValueKind == JsonValueKind.True;
    }

    private static bool SecretMatches(string supplied, string expected)
    {
        var left = Encoding.UTF8.GetBytes(supplied);
        var right = Encoding.UTF8.GetBytes(expected);
        return left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);
    }

    internal sealed record SkillResponse(string Text, bool EndSession, bool AwaitingShutdownConfirmation = false);
}
