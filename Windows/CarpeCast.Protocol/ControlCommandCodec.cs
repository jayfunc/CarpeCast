using System.Globalization;
using System.Text;

namespace CarpeCast.Protocol;

public sealed record ControlCommand(string Name, long? PositionMs = null);

public sealed record CommandParseResult
{
    public bool Success { get; init; }
    public string? Error { get; init; }
    public bool Ignored { get; init; }
    public ControlCommand? Command { get; init; }

    public static CommandParseResult Fail(string error) => new() { Error = error };
}

public static class ControlCommandCodec
{
    public const string ConnectRequest = "CONNECT_REQUEST";
    public const string DisconnectRequest = "DISCONNECT_REQUEST";
    public const string TogglePlay = "TOGGLE_PLAY";
    public const string Play = "PLAY";
    public const string Pause = "PAUSE";
    public const string Next = "NEXT";
    public const string Previous = "PREV";
    public const string SeekPrefix = "SEEK:";
    public const int MaxCommandBytes = 256;

    public static string BuildConnectRequest() => ConnectRequest;
    public static string BuildDisconnectRequest() => DisconnectRequest;
    public static string BuildTogglePlay() => TogglePlay;
    public static string BuildPlay() => Play;
    public static string BuildPause() => Pause;
    public static string BuildNext() => Next;
    public static string BuildPrevious() => Previous;

    public static string BuildSeek(long positionMs)
    {
        if (positionMs < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(positionMs));
        }

        return SeekPrefix + positionMs.ToString(CultureInfo.InvariantCulture);
    }

    public static CommandParseResult Parse(string? text)
    {
        if (text is null)
        {
            return CommandParseResult.Fail("type");
        }
        if (text.Length == 0)
        {
            return CommandParseResult.Fail("empty");
        }
        if (Encoding.UTF8.GetByteCount(text) > MaxCommandBytes)
        {
            return CommandParseResult.Fail("too-long");
        }
        if (text.IndexOf('\r') >= 0
            || text.IndexOf('\n') >= 0
            || text.IndexOf('\t') >= 0
            || !string.Equals(text, text.Trim(), StringComparison.Ordinal))
        {
            return CommandParseResult.Fail("whitespace");
        }

        return text switch
        {
            ConnectRequest => new CommandParseResult
            {
                Success = true,
                Command = new ControlCommand(ConnectRequest)
            },
            DisconnectRequest => new CommandParseResult
            {
                Success = true,
                Command = new ControlCommand(DisconnectRequest)
            },
            TogglePlay => new CommandParseResult
            {
                Success = true,
                Command = new ControlCommand(TogglePlay)
            },
            Play => new CommandParseResult
            {
                Success = true,
                Command = new ControlCommand(Play)
            },
            Pause => new CommandParseResult
            {
                Success = true,
                Command = new ControlCommand(Pause)
            },
            Next => new CommandParseResult
            {
                Success = true,
                Command = new ControlCommand(Next)
            },
            Previous => new CommandParseResult
            {
                Success = true,
                Command = new ControlCommand(Previous)
            },
            _ => ParseSeek(text)
        };
    }

    private static CommandParseResult ParseSeek(string text)
    {
        if (!text.StartsWith(SeekPrefix, StringComparison.Ordinal))
        {
            return new CommandParseResult { Success = true, Ignored = true };
        }

        var positionText = text[SeekPrefix.Length..];
        if (positionText.Length == 0)
        {
            return CommandParseResult.Fail("seek");
        }

        foreach (var ch in positionText)
        {
            if (ch is < '0' or > '9')
            {
                return CommandParseResult.Fail("seek");
            }
        }

        if (!long.TryParse(positionText, NumberStyles.None, CultureInfo.InvariantCulture, out var position)
            || position < 0)
        {
            return CommandParseResult.Fail("seek");
        }

        return new CommandParseResult
        {
            Success = true,
            Command = new ControlCommand("SEEK", position)
        };
    }
}
