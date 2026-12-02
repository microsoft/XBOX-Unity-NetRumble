using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.CloudSaves
{
    /// <summary>
    /// A buffer that the game owns, for the value of one key of the signed-in player's user data.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Make each value once, at start-up, and give it to <see cref="PlayerUserData.Read"/> again and again.
    /// The value makes its buffer of <see cref="PlayerUserData.MaxValueLength"/>
    /// characters when you make it, and a read allocates nothing in it.
    /// </para>
    /// <para>
    /// A read empties the value when it starts. The value gets the text of the key during the pump,
    /// just before the read ends with success. After a failure, a cancel or a time-out, the value stays empty.
    /// After a successful read, <see cref="Exists"/> tells whether the player has the key.
    /// A player who never wrote the key has none, and that is no failure.
    /// </para>
    /// <para>
    /// One read at a time can fill a value. The value keeps its text until the next read into it starts.
    /// Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class UserDataValue
    {
        private readonly char[] _text = new char[PlayerUserData.MaxValueLength];
        private int _length;
        private bool _exists;

        // The operation of the read that may fill the value,
        // and the key that it reads. A value with a pending reader is busy.
        private OperationHandle _reader;
        private string _key;

        /// <summary>
        /// Gets a value that is true when the last read that ended with success found the key.
        /// </summary>
        public bool Exists
        {
            [HotPath]
            get => _exists;
        }

        /// <summary>
        /// Gets the number of characters of <see cref="Text"/>.
        /// It is 0 when the key does not exist, and when its value is empty.
        /// </summary>
        public int Length
        {
            [HotPath]
            get => _length;
        }

        /// <summary>
        /// Gets a value that is true while a read runs into the value.
        /// </summary>
        /// <remarks>
        /// A busy value refuses another read. It becomes free when its read ends,
        /// also by a cancel, a time-out or the release of the handle.
        /// </remarks>
        public bool IsReading
        {
            [HotPath]
            get => _reader.Status == OperationStatus.Pending;
        }

        /// <summary>
        /// Gets the text of the value: <see cref="Length"/> characters, as PlayFab keeps them.
        /// </summary>
        /// <remarks>
        /// The text stays until the next read into this value starts, so copy it when you need it longer.
        /// The PlayFab adapter copies the text as it came, and it does not check it.
        /// The title's own tools can write the key too, so check the text before you use it.
        /// </remarks>
        public ReadOnlySpan<char> Text
        {
            [HotPath]
            get => new ReadOnlySpan<char>(_text, 0, _length);
        }

        // The key that the running read asks for.
        internal string Key
        {
            [HotPath]
            get => _key;
        }

        // Starts a read into the value: the value empties, and only this operation may fill it.
        [HotPath]
        internal void BeginRead(OperationHandle reader, string key)
        {
            _reader = reader;
            _key = key;
            Clear();
        }

        // True when this operation is the read that may fill the value.
        [HotPath]
        internal bool IsReadBy(OperationHandle operation) => _reader == operation;

        [HotPath]
        internal void Clear()
        {
            _length = 0;
            _exists = false;
        }

        // Keeps the text of the key that the read found. A null text is an empty value.
        // BufferTooSmall, with an empty value, when the text is longer than the buffer:
        // something other than the PlayFab adapter wrote a longer value under the key.
        [HotPath]
        internal KitResult Fill(string text)
        {
            Clear();
            int length = text == null ? 0 : text.Length;
            if (length > _text.Length)
            {
                return KitResult.Failure(KitErrorCode.BufferTooSmall);
            }

            for (int index = 0; index < length; index++)
            {
                _text[index] = text[index];
            }

            _length = length;
            _exists = true;
            return KitResult.Success;
        }
    }
}