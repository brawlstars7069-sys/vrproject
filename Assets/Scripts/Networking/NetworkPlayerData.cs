using System;
using Unity.Collections;
using Unity.Netcode;

namespace MageArena.Multiplayer
{
    public enum MatchPhase : byte
    {
        Lobby = 0,
        Playing = 1,
        MatchOver = 2
    }

    /// <summary>
    /// Compact replicated roster & scoreboard entry for each connected player (up to 6).
    /// </summary>
    public struct NetworkPlayerData : INetworkSerializable, IEquatable<NetworkPlayerData>
    {
        public ulong ClientId;
        public FixedString32Bytes PlayerName;
        public bool IsHost;
        public bool IsReady;
        public int Kills;
        public int Deaths;
        public int Assists;
        public int PingMs;
        public int SpawnSlot;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ClientId);
            serializer.SerializeValue(ref PlayerName);
            serializer.SerializeValue(ref IsHost);
            serializer.SerializeValue(ref IsReady);
            serializer.SerializeValue(ref Kills);
            serializer.SerializeValue(ref Deaths);
            serializer.SerializeValue(ref Assists);
            serializer.SerializeValue(ref PingMs);
            serializer.SerializeValue(ref SpawnSlot);
        }

        public bool Equals(NetworkPlayerData other)
        {
            return ClientId == other.ClientId
                && PlayerName.Equals(other.PlayerName)
                && IsHost == other.IsHost
                && IsReady == other.IsReady
                && Kills == other.Kills
                && Deaths == other.Deaths
                && Assists == other.Assists
                && PingMs == other.PingMs
                && SpawnSlot == other.SpawnSlot;
        }
    }
}
