namespace Anima.C2E.Caos;

/// <summary>A queued message (MessageQueue @004A83E0).</summary>
public sealed record CaosMessage(ICaosScripted To, ICaosAgent? From, int Message, CaosVar P1, CaosVar P2, int Due);
