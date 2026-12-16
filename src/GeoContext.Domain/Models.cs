namespace GeoContext;

public record Assertion(string AgentDid, long Timestamp, string Nonce, string Signature, string Payload);
public record Verified(string Subject, string Nonce, long Expires);
public record Ticket(string Id, string Subject, long Expires);
public record UsedNonce(string Id, long Expires);
public record LoginAttempt(string Id, long Expires);
