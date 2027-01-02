using HappyCheats.Core;
using HappyCheats.Core.EldenRing;

namespace HappyCheats.Tests;

internal static partial class EldenRingExpansionMemoryTests
{
    private static void RunTransitionTests()
    {
        const long playerSlot = Fixture.World + 0x1E508;
        const long hitFlags = Fixture.Player + 0x538;
        const long resourceFlags = Fixture.Data + 0x19B;
        Run("area load between status and refill keeps the connection and defers owned flag cleanup", () =>
        {
            using var f = new Fixture();
            using var session = new EldenRingSession(new EldenRingModule.MemoryAdapter(f.Runtime));
            f.Memory.Put(resourceFlags, [0x41]);
            var before = session.Command(session.Poll(), "er_invulnerability", true);
            before = session.Command(before, "er_damage_protection", true);
            before = session.Command(before, "er_health", true);
            f.Memory.Int(Fixture.Data + 0x138, 30);
            var writes = f.Memory.Writes.Count;
            var checks = 0;
            f.Memory.OnCheck = () =>
            {
                if (++checks != 2) return; // The poll saw a living character, the refill no longer can.
                f.Memory.Ptr(playerSlot, 0);
                f.Memory.ReadAddresses.Clear();
            };
            var waiting = session.Poll();
            Assert(waiting.Connected && !waiting.Ready && waiting.SessionId != before.SessionId);
            Assert(waiting.Values.Count == 0 && !waiting.Enabled.Values.Any(value => value));
            Assert(!session.Poll().Ready && f.Memory.Disposals == 0);
            Assert(!session.Command(before, "er_damage_protection", false).Ready);
            Assert(f.Memory.Writes.Count == writes && !f.Memory.ReadAddresses.Contains(hitFlags)
                && !f.Memory.ReadAddresses.Contains(resourceFlags));

            f.Memory.OnCheck = null;
            f.Memory.Ptr(playerSlot, Fixture.Player);
            var ready = session.Poll();
            Assert(ready.Connected && ready.Ready && ready.SessionId != before.SessionId);
            Assert(!ready.Enabled.Values.Any(value => value) && f.Memory.UInt(hitFlags) == 0);
            Assert(f.Memory.Read(resourceFlags, 1)[0] == 0x41 && f.Memory.Int(Fixture.Data + 0x138) == 30);
            Fails(() => session.Command(before, "er_restore", null));
            Assert(session.Command(ready, "er_health", true).Enabled["er_health"]);
            Assert(f.Memory.Int(Fixture.Data + 0x138) == 100 && f.Memory.UInt(hitFlags) == 0);
        });
        Run("replacement after a partial periodic refill stops the remaining writes until restored", () =>
        {
            using var f = new Fixture();
            using var session = new EldenRingSession(new EldenRingModule.MemoryAdapter(f.Runtime));
            var before = session.Command(session.Poll(), "er_health", true);
            before = session.Command(before, "er_fp", true);
            f.Memory.Int(Fixture.Data + 0x138, 35);
            f.Memory.Int(Fixture.Data + 0x148, 20);
            f.Memory.Writes.Clear();
            f.Memory.OnWrite = f.ChangeResourceOwner;
            var waiting = session.Poll();
            f.Memory.OnWrite = null;
            Assert(waiting.Connected && !waiting.Ready && waiting.SessionId != before.SessionId);
            var ready = session.Poll();
            Assert(ready.Ready && !ready.Enabled.Values.Any(value => value));
            Assert(f.Memory.Writes.Single().Address == Fixture.Data + 0x138);
            Assert(session.Command(ready, "er_fp", true).Enabled["er_fp"]);
            Assert(f.Memory.Writes.Count == 2 && f.Memory.Writes.Last().Address == 0xC00000 + 0x148);
        });
        Run("load during flag reapplication readback keeps original bits for Disable all", () =>
        {
            using var f = new Fixture();
            using var session = new EldenRingSession(new EldenRingModule.MemoryAdapter(f.Runtime));
            var before = session.Command(session.Poll(), "er_damage_protection", true);
            f.Memory.UInt(hitFlags, 0x40);
            f.Memory.OnWrite = () => f.Memory.Ptr(playerSlot, 0);
            var waiting = session.Poll();
            Assert(waiting.Connected && !waiting.Ready && !waiting.Enabled["er_damage_protection"]);
            session.Command(before, "disable_all", null);
            f.Memory.OnWrite = null;
            f.Memory.Ptr(playerSlot, Fixture.Player);
            Assert(session.Poll().Ready && f.Memory.UInt(hitFlags) == 0x40);
            Assert(!session.Poll().Enabled["er_damage_protection"] && f.Memory.Writes.Count == 3);
        });
        Run("a load after a rune write reports an interrupted action without replaying it", () =>
        {
            using var f = new Fixture();
            using var session = new EldenRingSession(new EldenRingModule.MemoryAdapter(f.Runtime));
            var before = session.Poll();
            f.Memory.OnWrite = () => f.Memory.Ptr(playerSlot, 0);
            try
            {
                session.SetValue(before, "er_add_runes", 100);
                throw new Exception("A partial one-shot action must not report success.");
            }
            catch (EldenRingCharacterChangedException) { }
            f.Memory.OnWrite = null;
            Assert(!session.Poll().Ready);
            f.Memory.Ptr(playerSlot, Fixture.Player);
            var ready = session.Poll();
            Assert(ready.Ready && ready.Connected && ready.SessionId != before.SessionId);
            Fails(() => session.SetValue(before, "er_add_runes", 100));
            Assert(session.Poll().Ready && f.Memory.Int(Fixture.PlayerData + 0x6C) == 1100);
            Assert(f.Memory.Writes.Single().Address == Fixture.PlayerData + 0x6C);
        });
        Run("offline and ownership failures during a refill still fail the poll", () =>
        {
            Action<Fixture>[] blockers = [
                f => f.Memory.Put(Fixture.Game + 0xBC8, [1]),
                f => f.Memory.Ptr(Fixture.Data + 8, 0xD00000),
                f => f.Memory.EnvironmentError = true,
                f => f.Memory.WriteError = true
            ];
            foreach (var block in blockers)
            {
                using var f = new Fixture();
                using var session = new EldenRingSession(new EldenRingModule.MemoryAdapter(f.Runtime));
                session.Command(session.Poll(), "er_health", true);
                f.Memory.Int(Fixture.Data + 0x138, 60);
                var checks = 0;
                f.Memory.OnCheck = () => { if (++checks == 2) block(f); };
                Fails(() => session.Poll());
                Assert(f.Memory.Writes.Count == 1);
            }
        });
    }
}
