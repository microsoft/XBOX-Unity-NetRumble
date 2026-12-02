using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Chat
{
    // The received typed texts that wait for the game's text check, oldest first, in a ring of fixed size.
    // Each entry keeps its sender's record and the generation that the record had,
    // so the text of a player who left is dropped. It keeps the SDK's string of each text.
    // A string does not change, so the entry stays valid after Party's batch has ended. Use it on the main thread only.
    internal sealed class ReceivedChatTexts
    {
        private readonly RemoteChatPlayer[] _senders;
        private readonly int[] _generations;
        private readonly string[] _texts;

        // The texts are in the ring from _oldest on, _count of them.
        private int _oldest;
        private int _count;

        // Allocates the ring here, at setup.
        internal ReceivedChatTexts(int capacity)
        {
            _senders = new RemoteChatPlayer[capacity];
            _generations = new int[capacity];
            _texts = new string[capacity];
        }

        internal int Count
        {
            [HotPath]
            get => _count;
        }

        // False when the ring is full. Then the text is not kept.
        [HotPath]
        internal bool TryAdd(RemoteChatPlayer sender, string text)
        {
            if (_count == _texts.Length)
            {
                return false;
            }

            int index = (_oldest + _count) % _texts.Length;
            _senders[index] = sender;
            _generations[index] = sender.Generation;
            _texts[index] = text;
            _count++;
            return true;
        }

        // The oldest text, or null when the ring is empty.
        [HotPath]
        internal string OldestText() => _count == 0 ? null : _texts[_oldest];

        // The sender of the oldest text while its record still serves that sender.
        // Null after the sender left, and when the ring is empty.
        [HotPath]
        internal RemoteChatPlayer OldestSender()
        {
            if (_count == 0)
            {
                return null;
            }

            RemoteChatPlayer sender = _senders[_oldest];
            return sender.Generation == _generations[_oldest] ? sender : null;
        }

        // True when the oldest text is this string object. The chat calls it after a call into the game's text check,
        // because a check that calls the PlayFab adapter can empty the ring, and the ring can fill again during
        // that call (IChatTextCheck). It needs a separate string object for each text in the ring.
        // The SDK makes a new string for each text that is not empty (Converters.cs, line 90,
        // in the SDK's Party layer), and PlayerChat.OnTextReceived drops blank texts before they reach the ring.
        [HotPath]
        internal bool IsOldest(string text) => _count > 0 && ReferenceEquals(_texts[_oldest], text);

        // Does nothing when the ring is empty, so the count never goes below zero.
        [HotPath]
        internal void RemoveOldest()
        {
            if (_count == 0)
            {
                return;
            }

            _senders[_oldest] = null;
            _texts[_oldest] = null;
            _oldest = (_oldest + 1) % _texts.Length;
            _count--;
        }

        [HotPath]
        internal void Clear()
        {
            while (_count > 0)
            {
                RemoveOldest();
            }

            _oldest = 0;
        }
    }
}
