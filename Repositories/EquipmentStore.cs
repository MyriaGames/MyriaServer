using System.Text.Json;
using Myria.Lib.Core.Models.Dto;

namespace Myria.Server.ClassicRealm.Repositories
{
    /// <summary>A character's equipment as stored in <c>Characters.EquipmentJson</c> (v0.3 revamp:
    /// every occupied slot as an <see cref="EquippedPiece"/>).</summary>
    public static class EquipmentStore
    {
        public static List<EquippedPiece> Read(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new();
            try { return JsonSerializer.Deserialize<List<EquippedPiece>>(json) ?? new(); }
            catch (JsonException) { return new(); }
        }

        public static string? Write(List<EquippedPiece> pieces) =>
            pieces.Count == 0 ? null : JsonSerializer.Serialize(pieces);

        /// <summary>The item id worn in <paramref name="slot"/>, or null.</summary>
        public static string? ItemIn(string? json, string slot) =>
            Read(json).FirstOrDefault(p => string.Equals(p.Slot, slot, StringComparison.OrdinalIgnoreCase))?.ItemId;
    }
}
