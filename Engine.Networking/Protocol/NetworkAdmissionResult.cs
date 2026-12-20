namespace Engine.Networking.Protocol;

public readonly record struct NetworkAdmissionResult
{
    private readonly NetworkAdmissionReason _reason;

    private NetworkAdmissionResult(
        bool isAccepted,
        NetworkAdmissionReason reason)
    {
        IsAccepted = isAccepted;
        _reason = reason;
    }

    public bool IsAccepted { get; }

    // The default value is a denial, not an implicit acceptance.
    public NetworkAdmissionReason Reason =>
        IsAccepted
            ? NetworkAdmissionReason.None
            : _reason == NetworkAdmissionReason.None
                ? NetworkAdmissionReason.AdmissionDenied
                : _reason;

    public static NetworkAdmissionResult Accept() =>
        new(true, NetworkAdmissionReason.None);

    public static NetworkAdmissionResult Reject(
        NetworkAdmissionReason reason)
    {
        if (reason == NetworkAdmissionReason.None ||
            !Enum.IsDefined(reason))
        {
            throw new ArgumentOutOfRangeException(nameof(reason));
        }

        return reason == NetworkAdmissionReason.AdmissionDenied
            ? default
            : new NetworkAdmissionResult(false, reason);
    }
}
