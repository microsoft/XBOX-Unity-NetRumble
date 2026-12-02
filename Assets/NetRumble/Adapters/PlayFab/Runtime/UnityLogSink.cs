using System;
using System.Globalization;
using UnityEngine;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // Keeps the log of the PlayFab adapter, and writes it to the Unity console on request.
    // Write runs on hot paths. It only copies each message into buffers that the sink made at start-up.
    // It keeps the newest messages: when the buffers are full, it overwrites the oldest message and counts it.
    // WriteToConsole runs outside the hot paths. Unity's console API takes a string, so each message that reaches
    // the console allocates. So the runtime calls it each frame only when the game turned on KitDiagnostics.ConsoleLog,
    // and otherwise only when the start or the shutdown fails, which is never steady state.
    // Use it on the main thread only.
    internal sealed class UnityLogSink : ILogSink
    {
        // The most characters of details that the sink keeps for one message. It cuts longer details.
        internal const int DetailsCapacity = 256;

        private const string Prefix = KitPackage.DisplayName + ": ";
        private const string Separator = " ";
        private const string ConsoleFormat = "{0}";
        private const string DroppedMessage =
            "The PlayFab adapter dropped older log messages, because its log buffer was full. Dropped messages:";

        private readonly LogLevel[] _levels;
        private readonly string[] _messages;
        private readonly int[] _detailLengths;
        private readonly char[] _details;
        private int _first;
        private int _count;
        private long _dropped;

        // capacity: the most messages that the sink keeps. The caller checks the range.
        internal UnityLogSink(int capacity)
        {
            _levels = new LogLevel[capacity];
            _messages = new string[capacity];
            _detailLengths = new int[capacity];
            _details = new char[capacity * DetailsCapacity];
        }

        [HotPath]
        public void Write(in LogEntry entry)
        {
            int capacity = _levels.Length;
            if (_count == capacity)
            {
                _first = (_first + 1) % capacity;
                _count--;
                _dropped++;
            }

            int slot = (_first + _count) % capacity;
            ReadOnlySpan<char> details = entry.Details;
            int length = details.Length < DetailsCapacity ? details.Length : DetailsCapacity;
            int offset = slot * DetailsCapacity;
            for (int index = 0; index < length; index++)
            {
                _details[offset + index] = details[index];
            }

            _levels[slot] = entry.Level;
            _messages[slot] = entry.Message;
            _detailLengths[slot] = length;
            _count++;
        }

        // Writes one message to the Unity console at once. Use it only outside the hot paths,
        // for a failure that the game must see, for example before the runtime exists.
        internal static void WriteNow(LogLevel level, string message)
        {
            WriteLine(level, Prefix + message);
        }

        // Gives every kept message to the Unity console, oldest first,
        // and empties the buffers. It allocates, so it is not a hot path.
        internal void WriteToConsole()
        {
            if (_dropped > 0)
            {
                WriteLine(
                    LogLevel.Warning,
                    Prefix + DroppedMessage + Separator + _dropped.ToString(CultureInfo.InvariantCulture));
                _dropped = 0;
            }

            while (_count > 0)
            {
                int slot = _first;
                int length = _detailLengths[slot];
                string line = length == 0
                    ? Prefix + _messages[slot]
                    : Prefix + _messages[slot] + Separator + new string(_details, slot * DetailsCapacity, length);
                WriteLine(_levels[slot], line);
                _messages[slot] = null;
                _first = (_first + 1) % _levels.Length;
                _count--;
            }
        }

        // The console write happens after the call to Write, so a stack trace would show this step and not the caller.
        // The text goes in as an argument and never as the format, so braces in cleaned untrusted text stay text.
        private static void WriteLine(LogLevel level, string line)
        {
            Debug.LogFormat(LogTypeOf(level), LogOption.NoStacktrace, null, ConsoleFormat, line);
        }

        private static LogType LogTypeOf(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Error:
                    return LogType.Error;
                case LogLevel.Warning:
                    return LogType.Warning;
                default:
                    return LogType.Log;
            }
        }
    }
}
