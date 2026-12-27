using Watch2Gether.Client.Networking;

namespace Watch2Gether.Client.Models;

internal sealed record Movie(string Name, string Route, string Token, PlaybackSync Sync);
