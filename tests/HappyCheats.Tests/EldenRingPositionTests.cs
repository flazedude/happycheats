namespace HappyCheats.Tests;

internal static partial class EldenRingExpansionMemoryTests
{
    private static void RunPositionTests()
    {
        const long physics = 0xD00000, ride = 0xE00000, node = 0xF00000;
        const long local = physics + 0x70, map = Fixture.Player + 0x6C0;
        static void Move(Fixture f, float x)
        {
            f.Memory.Put(local, BitConverter.GetBytes(x));
            f.Memory.Put(map, BitConverter.GetBytes(50f + x));
        }
        static Fixture Setup()
        {
            var f = new Fixture();
            f.Memory.Ptr(Fixture.Modules + 0x68, physics);
            f.Memory.Ptr(physics + 8, Fixture.Player);
            f.Memory.Ptr(physics + 0x20, Fixture.Data);
            f.Memory.Put(physics + 0x92, [1, 1]);
            f.Memory.Put(physics + 0x1D0, [0]);
            f.Memory.Ptr(Fixture.Modules + 0xE8, ride);
            f.Memory.Ptr(ride + 8, Fixture.Player);
            f.Memory.Ptr(ride + 0x10, node);
            f.Memory.Put(ride + 0x162, [0, 0]);
            f.Memory.Int(node + 0x50, 0);
            f.Memory.Put(Fixture.Player + 0x30, new byte[16]);
            f.Memory.Int(Fixture.Player + 0x30, 0x0A000000);
            f.Memory.Put(map, new byte[20]);
            f.Memory.Int(map + 16, 0x0A000000);
            f.Memory.Put(local, new byte[12]);
            f.Memory.Int(local + 12, 12345);
            Move(f, 5f);
            return f;
        }
        Run("on-foot bookmark, return and single undo only write local XYZ", () =>
        {
            using var f = Setup();
            var state = f.Runtime.Read();
            Fails(() => f.Runtime.Position(state, "er_teleport"));
            f.Runtime.Position(state, "er_save_position");
            Move(f, 10f);
            Assert(f.Memory.Writes.Count == 0);
            f.Runtime.Position(state, "er_teleport");
            Assert(BitConverter.ToSingle(f.Memory.Read(local, 4)) == 5f && f.Memory.Int(local + 12) == 12345);
            Move(f, 5f); // Simulate the game's map-coordinate refresh on the next frame.
            f.Runtime.Position(state, "er_undo_teleport");
            Assert(BitConverter.ToSingle(f.Memory.Read(local, 4)) == 10f);
            Move(f, 10f);
            Fails(() => f.Runtime.Position(state, "er_undo_teleport"));
            f.Runtime.ClearPositions();
            Fails(() => f.Runtime.Position(state, "er_teleport"));
            Assert(f.Memory.Writes.Count == 2 && f.Memory.Writes.All(w => w.Address == local && w.Bytes.Length == 12));
        });
        Run("unsafe, distant, unowned or mismatched position targets block return", () =>
        {
            Action<Fixture>[] changes = [
                f => Move(f, 106f), f => Move(f, float.NaN), f => Move(f, float.PositiveInfinity),
                f => f.Memory.Int(map + 16, 0x0A010000), f => f.Memory.Put(map, BitConverter.GetBytes(15f)),
                f => f.Memory.Int(Fixture.Player + 0x34, 8), f => f.Memory.Put(physics + 0x92, [0]),
                f => f.Memory.Put(physics + 0x1D0, [1]), f => f.Memory.Int(node + 0x50, 5),
                f => f.Memory.Put(ride + 0x162, [1]), f => f.Memory.Put(ride + 0x163, [1]),
                f => f.Memory.Ptr(physics + 8, 0), f => f.Memory.Ptr(physics + 0x20, 0),
                f => f.Memory.Ptr(ride + 8, 0), f => f.Memory.Ptr(Fixture.Player + 0x580, Fixture.PlayerData + 8),
                f => f.ChangeResourceOwner(), f => f.Memory.Put(Fixture.Game + 0xBC8, [1])
            ];
            foreach (var change in changes)
            {
                using var f = Setup();
                var state = f.Runtime.Position(f.Runtime.Read(), "er_save_position");
                Move(f, 12f);
                change(f);
                Fails(() => f.Runtime.Position(state, "er_teleport"));
                Assert(f.Memory.Writes.Count == 0);
            }
        });
        Run("position rechecks movement before writing and rejects an unconfirmed return", () =>
        {
            using var f = Setup();
            var state = f.Runtime.Position(f.Runtime.Read(), "er_save_position");
            Move(f, 20f);
            int checks = 0;
            f.Memory.OnCheck = () => { if (++checks == 2) Move(f, 25f); };
            Fails(() => f.Runtime.Position(state, "er_teleport"));
            Assert(f.Memory.Writes.Count == 0);
            f.Memory.OnCheck = null;
            f.Memory.OnWrite = () => Move(f, 30f);
            Fails(() => f.Runtime.Position(state, "er_teleport"));
            f.Runtime.Read();
            Assert(f.Memory.Writes.Count == 1);
        });
    }
}
