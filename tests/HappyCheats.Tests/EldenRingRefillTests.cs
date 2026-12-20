using HappyCheats.Core.EldenRing;

namespace HappyCheats.Tests;

internal static partial class EldenRingExpansionMemoryTests
{
    private static void RunExtraRefillTests()
    {
        const long resistance = 0xD00000, poise = 0xE00000;
        string[] ids = ["er_resist_poison", "er_resist_rot", "er_resist_bleed", "er_resist_deathblight",
            "er_resist_frost", "er_resist_sleep", "er_resist_madness"];

        static void SetGauges(Fixture f)
        {
            f.Memory.Ptr(Fixture.Modules + 0x20, resistance);
            f.Memory.Ptr(resistance + 8, Fixture.Player);
            for (var i = 0; i < 7; i++)
            {
                f.Memory.Int(resistance + 0x10 + i * 4, 40 + i);
                f.Memory.Int(resistance + 0x2C + i * 4, 100 + i);
            }
        }
        static void SetPoise(Fixture f, float current, float maximum)
        {
            f.Memory.Ptr(Fixture.Modules + 0x48, poise);
            f.Memory.Ptr(poise + 8, Fixture.Player);
            f.Memory.Put(poise + 0x10, BitConverter.GetBytes(current));
            f.Memory.Put(poise + 0x18, BitConverter.GetBytes(maximum));
        }

        Run("extra refills distinguish periodic toggles from the one-shot clear", () =>
        {
            var features = EldenRingMemory.ExtraRefills;
            Assert(features.Where(f => f.IsToggle).Select(f => f.Id).SequenceEqual(ids.Prepend("er_poise")));
            Assert(features.Single(f => !f.IsToggle).Id == "er_clear_buildup");
            Assert(features.All(f => f.Name.Contains(" / ") && f.Description.Contains(" / ") && f.Hotkey == ""));
            using var fixture = new Fixture();
            Fails(() => fixture.Runtime.RefillExtra(new(true, ""), "er_unknown"));
            Assert(fixture.Memory.Reads == 0 && fixture.Memory.Writes.Count == 0);
        });
        Run("restoration availability follows individual player targets", () =>
        {
            using var f = new Fixture();
            var values = f.Runtime.Read().ExtraValues!;
            Assert(values["available_er_invulnerability"] == "false" && values["available_er_poise"] == "false");
            Assert(!values.ContainsKey("available_er_consumables") && ids.All(id => values["available_" + id] == "false"));
            SetPoise(f, 10, 20);
            SetGauges(f);
            f.Memory.Put(Fixture.Data + 0x19B, [0]);
            f.Memory.Remove(resistance + 0x14);
            values = f.Runtime.Read().ExtraValues!;
            Assert(!values.ContainsKey("available_er_invulnerability") && !values.ContainsKey("available_er_poise"));
            Assert(ids.Where(id => values.ContainsKey("available_" + id)).SequenceEqual(new[] { "er_resist_rot" }));
            Assert(f.Memory.Writes.Count == 0);
        });
        Run("each resistance refills only its remaining gauge to its own maximum", () =>
        {
            for (var i = 0; i < ids.Length; i++)
            {
                using var f = new Fixture();
                SetGauges(f);
                f.Memory.Remove(resistance + 0x10 + ((i + 1) % 7) * 4);
                var state = f.Runtime.RefillExtra(f.Runtime.Read(), ids[i]);
                var write = f.Memory.Writes.Single();
                Assert(write.Address == resistance + 0x10 + i * 4 && write.Bytes.Length == 4);
                Assert(BitConverter.ToInt32(write.Bytes) == 100 + i);
                f.Runtime.RefillExtra(state, ids[i]);
                Assert(f.Memory.Writes.Count == 1);
            }
        });
        Run("clear buildup skips full meters and never changes maxima or replays on read", () =>
        {
            using var f = new Fixture();
            SetGauges(f);
            f.Memory.Int(resistance + 0x18, 102);
            f.Runtime.RefillExtra(f.Runtime.Read(), "er_clear_buildup");
            Assert(f.Memory.Writes.Count == 6);
            for (var i = 0; i < 7; i++)
            {
                Assert(f.Memory.Int(resistance + 0x10 + i * 4) == 100 + i);
                Assert(f.Memory.Int(resistance + 0x2C + i * 4) == 100 + i);
            }
            f.Memory.Int(resistance + 0x18, 50);
            Assert(f.Runtime.Read().Ready && f.Memory.Int(resistance + 0x18) == 50);
        });
        Run("clear buildup validates all seven meters before the first write", () =>
        {
            using var f = new Fixture();
            SetGauges(f);
            foreach (var (current, maximum) in new[] { (-1, 50), (51, 50), (0, 0), (100, 100001) })
            {
                f.Memory.Int(resistance + 0x28, current);
                f.Memory.Int(resistance + 0x44, maximum);
                Fails(() => f.Runtime.RefillExtra(f.Runtime.Read(), "er_clear_buildup"));
                Assert(f.Memory.Writes.Count == 0);
            }
            Assert(f.Runtime.Refill(f.Runtime.Read(), true, false, false).Health == 100);
        });
        Run("clear buildup stops between writes on a character or environment change", () =>
        {
            Action<Fixture>[] changes = [
                f => f.Memory.Ptr(resistance + 8, Fixture.Player + 8),
                f => f.Memory.Put(Fixture.Game + 0xBC8, [1]),
                f => f.Memory.Int(Fixture.Data + 0x138, 0),
                f => f.ChangeResourceOwner()
            ];
            foreach (var change in changes)
            {
                using var f = new Fixture();
                SetGauges(f);
                f.Memory.OnWrite = () => change(f);
                Fails(() => f.Runtime.RefillExtra(f.Runtime.Read(), "er_clear_buildup"));
                Assert(f.Memory.Writes.Count == 1 && f.Memory.Int(resistance + 0x14) == 41);
            }
        });
        Run("poise refill copies only the current character's maximum float", () =>
        {
            using var f = new Fixture();
            SetPoise(f, 12.5f, 84.25f);
            var state = f.Runtime.RefillExtra(f.Runtime.Read(), "er_poise");
            var write = f.Memory.Writes.Single();
            Assert(write.Address == poise + 0x10 && write.Bytes.SequenceEqual(BitConverter.GetBytes(84.25f)));
            f.Runtime.RefillExtra(state, "er_poise");
            Assert(f.Memory.Writes.Count == 1);
        });
        Run("invalid poise ranges and missing or foreign modules cannot be written", () =>
        {
            using var f = new Fixture();
            var state = f.Runtime.Read();
            Fails(() => f.Runtime.RefillExtra(state, "er_poise"));
            Fails(() => f.Runtime.RefillExtra(state, ids[0]));
            foreach (var (current, maximum) in new[] { (float.NaN, 42f), (0f, float.PositiveInfinity),
                (-1f, 50f), (51f, 50f), (0f, 0f), (10f, 100001f) })
            {
                SetPoise(f, current, maximum);
                Fails(() => f.Runtime.RefillExtra(state, "er_poise"));
            }
            SetPoise(f, 20f, 50f);
            SetGauges(f);
            f.Memory.Ptr(poise + 8, Fixture.Player + 8);
            f.Memory.Ptr(resistance + 8, Fixture.Player + 8);
            Fails(() => f.Runtime.RefillExtra(state, "er_poise"));
            Fails(() => f.Runtime.RefillExtra(state, ids[0]));
            Assert(f.Memory.Writes.Count == 0);
        });
        Run("fresh module and maximum checks reject stale poise and resistance writes", () =>
        {
            foreach (var id in new[] { "er_poise", ids[0] })
            foreach (var replace in new[] { false, true })
            {
                using var f = new Fixture();
                SetGauges(f);
                SetPoise(f, 20f, 50f);
                var state = f.Runtime.Read();
                var checks = 0;
                f.Memory.OnCheck = () =>
                {
                    if (++checks != 2) return;
                    if (replace)
                    {
                        f.Memory.Ptr(Fixture.Modules + (id == "er_poise" ? 0x48 : 0x20), 0xF00000);
                        f.Memory.Ptr(0xF00000 + 8, Fixture.Player);
                    }
                    else if (id == "er_poise") SetPoise(f, 20f, 60f);
                    else f.Memory.Int(resistance + 0x2C, 120);
                };
                Fails(() => f.Runtime.RefillExtra(state, id));
                Assert(f.Memory.Writes.Count == 0);
            }
        });
    }
}
