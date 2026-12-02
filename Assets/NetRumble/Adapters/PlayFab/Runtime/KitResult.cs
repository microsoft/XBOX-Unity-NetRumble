using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// The result of a PlayFab adapter request: success or failure, an error code, the HRESULT,
    /// fixed description text and a retry hint.
    /// </summary>
    /// <remarks>
    /// Expected failures return a result. They never throw an exception.
    /// A failure that PlayFab Party reports also keeps Party's own error code in <see cref="PartyErrorCode"/>,
    /// because Party's error codes are not HRESULTs.
    /// A result is a small value type, so it allocates nothing.
    /// The default value is a success.
    /// </remarks>
    public readonly struct KitResult : IEquatable<KitResult>
    {
        private readonly KitErrorCode _code;
        private readonly int _hresult;
        private readonly uint _partyErrorCode;
        private readonly bool _retryMayHelp;

        private KitResult(KitErrorCode code, int hresult, uint partyErrorCode, bool retryMayHelp)
        {
            _code = code;
            _hresult = hresult;
            _partyErrorCode = partyErrorCode;
            _retryMayHelp = retryMayHelp;
        }

        /// <summary>
        /// Gets a successful result.
        /// </summary>
        public static KitResult Success
        {
            [HotPath]
            get => default;
        }

        /// <summary>
        /// Gets a value that is true when the request succeeded.
        /// </summary>
        public bool Succeeded
        {
            [HotPath]
            get => _code == KitErrorCode.None;
        }

        /// <summary>
        /// Gets a value that is true when the request failed.
        /// </summary>
        public bool Failed
        {
            [HotPath]
            get => _code != KitErrorCode.None;
        }

        /// <summary>
        /// Gets the error code. It is <see cref="KitErrorCode.None"/> for a success.
        /// </summary>
        public KitErrorCode Code
        {
            [HotPath]
            get => _code;
        }

        /// <summary>
        /// Gets the HRESULT of the failure, or 0 for a success.
        /// </summary>
        /// <remarks>
        /// A failure from an SDK call that returns an HRESULT keeps that HRESULT.
        /// Every other failure has the standard Windows HRESULT of its error code:
        /// a failure that the PlayFab adapter finds itself, and a failure that Party reports.
        /// Party's own code is in <see cref="PartyErrorCode"/>.
        /// </remarks>
        public int HResult
        {
            [HotPath]
            get => _hresult;
        }

        /// <summary>
        /// Gets the error code that PlayFab Party reported,
        /// with all 32 bits, or 0 when Party did not report the failure.
        /// </summary>
        /// <remarks>
        /// Party's error codes are not HRESULTs, so the result keeps them here and not in <see cref="HResult"/>.
        /// Party's own success code is 0, so 0 never stands for a Party failure.
        /// </remarks>
        public uint PartyErrorCode
        {
            [HotPath]
            get => _partyErrorCode;
        }

        /// <summary>
        /// Gets a value that is true when the same request may succeed later.
        /// </summary>
        /// <remarks>
        /// The PlayFab adapter does not retry by itself, unless the documentation of an operation says so.
        /// </remarks>
        public bool RetryMayHelp
        {
            [HotPath]
            get => _retryMayHelp;
        }

        /// <summary>
        /// Gets the fixed description text of the error code.
        /// </summary>
        /// <remarks>
        /// The text is a constant, so reading it allocates nothing.
        /// </remarks>
        public string Description
        {
            [HotPath]
            get => KitErrorInfo.Of(_code).Description;
        }

        /// <summary>
        /// Makes a failure that the PlayFab adapter found itself.
        /// </summary>
        /// <param name="code">The error code. <see cref="KitErrorCode.None"/> becomes
        /// <see cref="KitErrorCode.InternalError"/>, because a failure needs a reason.</param>
        /// <returns>A failure with the standard HRESULT and the retry hint of the code.</returns>
        [HotPath]
        public static KitResult Failure(KitErrorCode code)
        {
            KitErrorCode failure = FailureCode(code);
            KitErrorInfo info = KitErrorInfo.Of(failure);
            return new KitResult(failure, info.HResult, 0, info.RetryMayHelp);
        }

        /// <summary>
        /// Makes a failure from an SDK call that returns an HRESULT.
        /// </summary>
        /// <param name="code">The error code. <see cref="KitErrorCode.None"/> becomes
        /// <see cref="KitErrorCode.InternalError"/>, because a failure needs a reason.</param>
        /// <param name="hresult">
        /// The failure HRESULT that the SDK reported.
        /// A value that is not a failure HRESULT becomes the standard HRESULT of the code.
        /// For an error code of PlayFab Party, which is not an HRESULT, use <see cref="PartyFailure"/>.
        /// </param>
        /// <param name="retryMayHelp">True when the same request may succeed later.</param>
        /// <returns>A failure with the given HRESULT and retry hint.</returns>
        [HotPath]
        public static KitResult Failure(KitErrorCode code, int hresult, bool retryMayHelp)
        {
            KitErrorCode failure = FailureCode(code);
            int failureHResult = hresult < 0 ? hresult : KitErrorInfo.Of(failure).HResult;
            return new KitResult(failure, failureHResult, 0, retryMayHelp);
        }

        /// <summary>
        /// Makes a failure that PlayFab Party reported, with Party's own error code.
        /// </summary>
        /// <param name="code">The error code. <see cref="KitErrorCode.None"/> becomes
        /// <see cref="KitErrorCode.InternalError"/>, because a failure needs a reason.</param>
        /// <param name="partyErrorCode">The error code that Party returned.
        /// The result keeps all 32 bits in <see cref="PartyErrorCode"/>.</param>
        /// <param name="retryMayHelp">True when the same request may succeed later.</param>
        /// <returns>
        /// A failure with Party's error code, the standard HRESULT
        /// of <paramref name="code"/>, and the given retry hint.
        /// </returns>
        [HotPath]
        public static KitResult PartyFailure(KitErrorCode code, uint partyErrorCode, bool retryMayHelp)
        {
            KitErrorCode failure = FailureCode(code);
            return new KitResult(failure, KitErrorInfo.Of(failure).HResult, partyErrorCode, retryMayHelp);
        }

        /// <summary>
        /// Tells whether two results are equal.
        /// </summary>
        /// <param name="left">The first result.</param>
        /// <param name="right">The second result.</param>
        /// <returns>True when the code, the HRESULT, the Party error code and the retry hint are equal.</returns>
        [HotPath]
        public static bool operator ==(KitResult left, KitResult right) => left.Equals(right);

        /// <summary>
        /// Tells whether two results differ.
        /// </summary>
        /// <param name="left">The first result.</param>
        /// <param name="right">The second result.</param>
        /// <returns>True when the code, the HRESULT, the Party error code or the retry hint differ.</returns>
        [HotPath]
        public static bool operator !=(KitResult left, KitResult right) => !left.Equals(right);

        /// <summary>
        /// Tells whether this result equals another result.
        /// </summary>
        /// <param name="other">The other result.</param>
        /// <returns>True when the code, the HRESULT, the Party error code and the retry hint are equal.</returns>
        [HotPath]
        public bool Equals(KitResult other) =>
            _code == other._code
            && _hresult == other._hresult
            && _partyErrorCode == other._partyErrorCode
            && _retryMayHelp == other._retryMayHelp;

        /// <summary>
        /// Tells whether this result equals an object.
        /// </summary>
        /// <param name="obj">The object.</param>
        /// <returns>True when the object is an equal result.</returns>
        [HotPath]
        public override bool Equals(object obj) => obj is KitResult other && Equals(other);

        /// <summary>
        /// Gets a hash code for the result.
        /// </summary>
        /// <returns>The hash code.</returns>
        [HotPath]
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = ((int)_code * 397) ^ _hresult;
                hash = (hash * 397) ^ (int)_partyErrorCode;
                return (hash * 2) + (_retryMayHelp ? 1 : 0);
            }
        }

        private static KitErrorCode FailureCode(KitErrorCode code) =>
            code == KitErrorCode.None ? KitErrorCode.InternalError : code;
    }
}
