namespace SynapseFree.Core.Protocol;

public class RazerException : Exception
{
    public RazerException(string message) : base(message) { }
    public RazerException(string message, Exception inner) : base(message, inner) { }

    public RazerStatus? Status { get; init; }
}
