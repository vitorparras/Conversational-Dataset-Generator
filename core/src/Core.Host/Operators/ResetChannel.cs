namespace Core.Host.Operators;

/// <summary>How the link of a reset reaches the person: by e-mail, which the screen never shows; by hand, shown once; or by hand because the e-mail failed.</summary>
internal enum ResetChannel
{
    Mailed,
    ByHand,
    ByHandAfterMailFailed,
}
