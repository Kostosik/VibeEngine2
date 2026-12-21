namespace Engine.Networking.Transport;

// Optional internal coordination for native transports: one bounded input
// batch per NetworkSession.Update, without changing INetworkTransport.
internal interface ITransportPollScope
{
    // Exhausting a filter's event budget is not the same as an empty queue.
    bool HasDeferredEstablishmentEvents { get; }
    bool HasDeferredDisconnectEvents { get; }
    void BeginPoll();
    void EndPoll();
}
