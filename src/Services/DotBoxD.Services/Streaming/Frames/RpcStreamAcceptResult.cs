namespace DotBoxD.Services.Streaming.Frames;

internal enum RpcStreamAcceptResult
{
    Accepted,
    Consumed,
    Rejected,

    // The chunk arrived without granted credit under an inbound stream byte bound: the stream was aborted.
    CreditExceeded,
}
