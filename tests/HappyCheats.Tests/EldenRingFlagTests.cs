namespace HappyCheats.Tests;

internal static partial class EldenRingExpansionMemoryTests
{
    private static void RunFlagTests()
    {
        const long flags = Fixture.Data + 0x19B;
        const string protect = "er_invulnerability", freeFp = "er_free_fp", freeStamina = "er_free_stamina";
        Run("invulnerability and costs preserve every combination of pre-existing resource bits", () =>
        {
            foreach (var (id, mask) in new[] { (protect, 3), (freeFp, 4), (freeStamina, 8) })
            for (var initial = 0; initial < 16; initial++)
            {
                using var f = new Fixture();
                f.Memory.Put(flags - 1, [0xCD, (byte)(0xA0 | initial), 0xEF]);
                var state = f.Runtime.Read();
                Assert(state.FlagActive(id) == ((initial & mask) == mask));
                state = f.Runtime.SetPlayerFlag(state, id, true);
                Assert(state.FlagActive(id) && state.ResourceFlags == (0xA0 | initial | mask));
                f.Runtime.SetPlayerFlag(state, id, true);
                Assert(f.Memory.Writes.Count == ((initial & mask) == mask ? 0 : 1));
                // Changes outside the trainer's mask survive cleanup.
                f.Memory.Put(flags, [(byte)(0x50 | initial | mask)]);
                f.Runtime.SetPlayerFlag(state, id, false);
                Assert(f.Memory.Read(flags - 1, 3).SequenceEqual(new byte[] { 0xCD, (byte)(0x50 | initial), 0xEF }));
                Assert(f.Memory.Writes.All(w => w.Address == flags && w.Bytes.Length == 1));
            }
        });
        Run("resource flags coexist with each other and the separate incoming-hit flag", () =>
        {
            using var f = new Fixture();
            f.Memory.Put(flags, [0x81]);
            var state = f.Runtime.SetPlayerFlag(f.Runtime.Read(), "er_damage_protection", true);
            Assert(state.DamageProtected && !state.FlagActive(protect));
            foreach (var id in new[] { freeStamina, protect, freeFp }) state = f.Runtime.SetPlayerFlag(state, id, true);
            Assert(state.ResourceFlags == 0x8F && state.DamageProtected);
            state = f.Runtime.SetPlayerFlag(state, protect, false);
            Assert(state.ResourceFlags == 0x8D && state.DamageProtected && !state.FlagActive(protect));
            f.Runtime.ReleasePlayerFlags();
            var restored = f.Runtime.Read();
            Assert(restored.ResourceFlags == 0x81 && !restored.DamageProtected);
        });
        Run("missing flag data blocks only its control and off never clears unowned bits", () =>
        {
            using var f = new Fixture();
            f.Memory.Remove(flags);
            var state = f.Runtime.Read();
            Assert(state.Ready && !state.FlagActive(protect));
            Fails(() => f.Runtime.SetPlayerFlag(state, protect, true));
            f.Memory.Put(flags, [0x0F]);
            f.Runtime.SetPlayerFlag(state, protect, false);
            Assert(f.Memory.Writes.Count == 0 && f.Runtime.Read().ResourceFlags == 0x0F);
            f.Memory.Remove(flags);
            Assert(f.Runtime.Refill(state, false, true, false).FP == 80);
        });
        Run("temporary absence holds cleanup for the same resource owner without stale writes", () =>
        {
            foreach (var address in new[] { Fixture.Player + 0x190, Fixture.Modules, Fixture.Player + 0x580 })
            {
                using var f = new Fixture();
                f.Memory.Put(flags, [0x42]);
                var state = f.Runtime.SetPlayerFlag(f.Runtime.Read(), protect, true);
                var saved = f.Memory.Read(address, 8);
                f.Memory.Ptr(address, 0);
                f.Memory.ReadAddresses.Clear();
                f.Runtime.SetPlayerFlag(state, protect, false);
                f.Runtime.ReleasePlayerFlags();
                Assert(f.Memory.Writes.Count == 1);
                if (address != Fixture.Player + 0x580) Assert(!f.Memory.ReadAddresses.Contains(flags));
                f.Memory.Put(address, saved);
                f.Runtime.ReleasePlayerFlags();
                Assert(f.Runtime.Read().ResourceFlags == 0x42 && f.Memory.Writes.Count == 2);
            }
        });
        Run("replacing only resource data releases old ownership while player cleanup still works", () =>
        {
            using var f = new Fixture();
            f.Memory.Put(flags, [1]);
            var state = f.Runtime.SetPlayerFlag(f.Runtime.Read(), protect, true);
            f.Runtime.SetPlayerFlag(state, "er_consumables", true);
            f.ChangeResourceOwner();
            const long replacement = 0xC00000 + 0x19B;
            f.Memory.Put(replacement, [0xF3]);
            f.Memory.ReadAddresses.Clear();
            f.Runtime.ReleasePlayerFlags();
            Assert(!f.Memory.ReadAddresses.Contains(flags));
            Assert(f.Memory.Writes.Count == 3 && f.Memory.Writes[^1].Address == Fixture.Player + 0x538);
            Assert(f.Runtime.Read().ResourceFlags == 0xF3 && !f.Runtime.Read().UnlimitedConsumables);
        });
        Run("reused character and resource addresses with new player data never receive old cleanup", () =>
        {
            using var f = new Fixture();
            f.Memory.Put(flags, [0]);
            f.Runtime.SetPlayerFlag(f.Runtime.Read(), freeStamina, true);
            f.Memory.Ptr(Fixture.Player + 0x580, 0xD00000);
            f.Memory.Put(flags, [0x0F]);
            f.Runtime.ReleasePlayerFlags();
            Assert(f.Memory.Writes.Count == 1 && f.Runtime.Read().ResourceFlags == 0x0F);
        });
        Run("concurrent resource byte changes, replacement and protected transitions prevent activation", () =>
        {
            Action<Fixture>[] changes = [
                f => f.Memory.Put(flags, [0x80]),
                f => f.ChangeResourceOwner(),
                f => f.Memory.Ptr(Fixture.Player + 0x580, 0xD00000),
                f => f.Memory.Put(Fixture.Game + 0xBC8, [1]),
                f => f.Memory.Int(Fixture.Session + 0x10, 1),
                f => f.Memory.EnvironmentError = true
            ];
            foreach (var change in changes)
            {
                using var f = new Fixture();
                f.Memory.Put(flags, [0]);
                var state = f.Runtime.Read();
                var checks = 0;
                f.Memory.OnCheck = () => { if (++checks == 2) change(f); };
                Fails(() => f.Runtime.SetPlayerFlag(state, protect, true));
                Assert(f.Memory.Writes.Count == 0);
            }
        });
        Run("cleanup waits for a verified offline state after a protected transition", () =>
        {
            using var f = new Fixture();
            f.Memory.Put(flags, [0x08]);
            f.Runtime.SetPlayerFlag(f.Runtime.Read(), freeFp, true);
            var checks = 0;
            f.Memory.OnCheck = () => { if (++checks == 2) f.Memory.EnvironmentError = true; };
            Fails(f.Runtime.ReleasePlayerFlags);
            Assert(f.Memory.Writes.Count == 1 && f.Memory.Read(flags, 1)[0] == 0x0C);
            f.Memory.EnvironmentError = false;
            f.Memory.OnCheck = null;
            f.Runtime.ReleasePlayerFlags();
            Assert(f.Runtime.Read().ResourceFlags == 0x08);
        });
        Run("partial activation readback fails and preserves the original two-bit value for cleanup", () =>
        {
            using var f = new Fixture();
            f.Memory.Put(flags, [0x01]);
            f.Memory.OnWrite = () => f.Memory.Put(flags, [0x82]);
            Fails(() => f.Runtime.SetPlayerFlag(f.Runtime.Read(), protect, true));
            f.Memory.OnWrite = null;
            f.Runtime.ReleasePlayerFlags();
            Assert(f.Runtime.Read().ResourceFlags == 0x81);
        });
        Run("missing resource data during off readback keeps cleanup pending", () =>
        {
            using var f = new Fixture();
            f.Memory.Put(flags, [0x02]);
            var state = f.Runtime.SetPlayerFlag(f.Runtime.Read(), protect, true);
            f.Memory.OnWrite = () =>
            {
                f.Memory.Put(flags, [0x43]);
                f.Memory.Ptr(Fixture.Modules, 0);
            };
            Assert(!f.Runtime.SetPlayerFlag(state, protect, false).Ready);
            f.Memory.OnWrite = null;
            f.Memory.Ptr(Fixture.Modules, Fixture.Data);
            f.Runtime.ReleasePlayerFlags();
            Assert(f.Runtime.Read().ResourceFlags == 0x42);
        });
    }
}
