namespace Core.Persistence.Content.Writing;

/// <summary>
/// Every attempt to write the item met another writing at the same link of the chain, when the event of the clearance was added: nothing was written, and the writing can be tried
/// again.
/// </summary>
public sealed class CustodyCollisionException : InvalidOperationException
{
    /// <summary>The refusal, with the words of whoever operates.</summary>
    public CustodyCollisionException()
        : base("Outra gravação chegou ao mesmo elo da cadeia antes, em todas as tentativas; nada foi gravado, e o pedido pode ser repetido.")
    {
    }

    /// <summary>The refusal, with the words given.</summary>
    /// <param name="message">What to tell whoever operates.</param>
    public CustodyCollisionException(string? message)
        : base(message)
    {
    }

    /// <summary>The refusal, with the failure that brought it.</summary>
    /// <param name="message">What to tell whoever operates.</param>
    /// <param name="innerException">The failure.</param>
    public CustodyCollisionException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
