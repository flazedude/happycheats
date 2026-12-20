using System.Numerics;

namespace HappyCheats.Core.EldenRing;

// A missing bookmark or unsafe starting position needs a new click, not a disconnect.
// Only raised before issuing a position write.
internal sealed class EldenRingPositionUnavailableException(string message) : InvalidOperationException(message);

public sealed partial class EldenRingMemory
{
    private const string PositionGroup = "Local travel / 区域内传送";
    internal static IReadOnlyList<FeatureDefinition> PositionControls { get; } =
    [
        new("er_save_position", "Save position / 记录位置",
            "Stand still on solid ground, on foot. Save a spot until loading or disconnecting. / 步行时在平地站稳，记录当前位置。加载或断开连接后清除。",
            "", false, PositionGroup),
        new("er_teleport", "Return to position / 返回记录位置",
            "Return on foot within 100 units of the same area. Check that the landing spot is still safe. / 在同一区域内步行时返回 100 个单位以内的记录点。请确认落点仍安全。",
            "", false, PositionGroup),
        new("er_undo_teleport", "Undo teleport / 撤销传送",
            "Return once to your previous spot under the same travel limits. / 在相同传送限制下返回上次传送前的位置，仅限一次。",
            "", false, PositionGroup)
    ];

    // Bookmarks hold coordinates and identity only. Resolve all addresses from the current player.
    private sealed record Spot(string Context, int Map, Guid BlockFrame, Vector3 Origin, Vector3 Local)
    {
        public bool SameFrame(Spot other) => Context == other.Context && Map == other.Map &&
            BlockFrame == other.BlockFrame && Vector3.DistanceSquared(Origin, other.Origin) < 0.25f;
    }
    private Spot? savedSpot, undoSpot;

    internal void ClearPositions()
    {
        lock (gate) savedSpot = undoSpot = null;
    }

    private (long Address, Spot Spot) ReadPosition(CaptureResult capture)
    {
        if (capture.PlayerContext.Length == 0) throw new IOException("Elden Ring position owner is unavailable.");
        var physics = OwnedModule(capture, 0x68, "physics");
        if (Pointer(physics + 0x20) != capture.Data)
            throw new IOException("The local physics and character data no longer match.");
        var ride = OwnedModule(capture, 0xE8, "ride state");
        var node = Pointer(ride + 0x10);
        if (node == 0 || Int32(node + 0x50) != 0 || !memory.Read(ride + 0x162, 2).AsSpan().SequenceEqual((ReadOnlySpan<byte>)[0, 0]))
            throw new EldenRingPositionUnavailableException("Dismount and stand still before using local travel. / 请先下马并站稳。");
        if (!memory.Read(physics + 0x92, 2).AsSpan().SequenceEqual((ReadOnlySpan<byte>)[1, 1]) || memory.Read(physics + 0x1D0, 1)[0] != 0)
            throw new EldenRingPositionUnavailableException("Stand still on solid ground before using local travel. / 请在平地站稳后使用传送。");

        static Vector3 Coordinates(byte[] bytes)
        {
            var result = new Vector3(BitConverter.ToSingle(bytes, 0), BitConverter.ToSingle(bytes, 4), BitConverter.ToSingle(bytes, 8));
            if (!(result.LengthSquared() < 100_000f * 100_000f))
                throw new IOException("Elden Ring returned invalid position coordinates.");
            return result;
        }
        var frame = new Guid(memory.Read(capture.Player + 0x30, 16));
        var block = memory.Read(capture.Player + 0x6C0, 20);
        int map = BitConverter.ToInt32(block, 16);
        if (map <= 0 || frame == Guid.Empty) throw new IOException("Elden Ring map data is unavailable.");
        var local = Coordinates(memory.Read(physics + 0x70, 12));
        return (physics + 0x70, new(capture.State.Context, map, frame, Coordinates(block) - local, local));
    }

    internal EldenRingState Position(EldenRingState expected, string feature)
    {
        if (!PositionControls.Any(item => item.Id == feature))
            throw new ArgumentException("Unknown Elden Ring position action.", nameof(feature));
        lock (gate)
        {
            var capture = CheckedCapture(expected);
            var (address, start) = ReadPosition(capture);
            void CheckStart()
            {
                var (currentAddress, current) = ReadPosition(CheckedCapture(expected));
                if (address != currentAddress || !start.SameFrame(current) || Vector3.DistanceSquared(start.Local, current.Local) > 0.01f)
                    throw new EldenRingPositionUnavailableException("Position changed. Stand still and try again. / 位置已改变，请站稳后重试。");
            }

            if (feature == "er_save_position")
            {
                CheckStart();
                savedSpot = start;
                undoSpot = null;
                return capture.State;
            }
            var undo = feature == "er_undo_teleport";
            var target = undo ? undoSpot : savedSpot;
            if (target == null)
                throw new EldenRingPositionUnavailableException(undo
                    ? "There is no teleport to undo in this session. / 本次连接没有可撤销的传送。"
                    : "Save a position in this session first. / 请先记录本次连接的位置。");
            if (!target.SameFrame(start) || Vector3.DistanceSquared(start.Local, target.Local) > 100f * 100f)
                throw new EldenRingPositionUnavailableException("Move within 100 units of the spot in the same area. / 请回到同一区域内距离记录点 100 个单位以内。");
            // One contiguous XYZ write. Leave W, map coordinates, rotation and save fields untouched.
            var bytes = new byte[12];
            BitConverter.TryWriteBytes(bytes, target.Local.X);
            BitConverter.TryWriteBytes(bytes.AsSpan(4), target.Local.Y);
            BitConverter.TryWriteBytes(bytes.AsSpan(8), target.Local.Z);
            WriteValue(address, bytes, CheckStart);
            undoSpot = undo ? null : start;
            var result = CheckedCapture(expected);
            var physics = OwnedModule(result, 0x68, "physics");
            if (physics + 0x70 != address || Pointer(physics + 0x20) != result.Data ||
                Int32(result.Player + 0x6D0) != target.Map || new Guid(memory.Read(result.Player + 0x30, 16)) != target.BlockFrame ||
                !memory.Read(address, 12).SequenceEqual(bytes))
                throw new IOException("Elden Ring did not confirm the position. Check your location before another action.");
            return result.State;
        }
    }
}
