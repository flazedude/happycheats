using HappyCheats.Core.EldenRing;

namespace HappyCheats.Tests;

internal static partial class EldenRingExpansionMemoryTests
{
    private static void RunEditorTests()
    {
        const long behavior = 0x1100000, speed = behavior + 0x17C8;
        const long vigor = Fixture.PlayerData + 0x3C, balance = Fixture.PlayerData + 0x6C;
        static Fixture EditorFixture()
        {
            var f = new Fixture();
            for (var n = 0; n < 8; n++) f.Memory.Int(vigor + n * 4, 10 + n);
            f.Memory.Ptr(Fixture.Modules + 0x28, behavior);
            f.Memory.Ptr(behavior + 8, Fixture.Player);
            f.Memory.Put(speed, BitConverter.GetBytes(1f));
            return f;
        }
        static string Key(string id) => EldenRingMemory.Editors.Single(item => item.Id == id).ChoiceValueKey!;

        Run("editor metadata rejects unknown IDs and invalid input before reading memory", () =>
        {
            using var f = EditorFixture();
            var reads = f.Memory.Reads;
            Assert(EldenRingMemory.Editors.Count == 11);
            Fails(() => f.Runtime.SetEditor(new(true, ""), "er_unknown", 1));
            foreach (var editor in EldenRingMemory.Editors)
            {
                Assert(!editor.IsToggle && editor.Number is { Step: 1 } && !string.IsNullOrEmpty(editor.ChoiceValueKey));
                var (min, max) = editor.Id switch
                {
                    "er_add_runes" => (1, 999_999_999), "er_speed" => (50, 200), "er_level" => (1, 713), _ => (1, 99)
                };
                Assert(editor.Number!.Minimum == min && editor.Number.Maximum == max);
                Fails(() => f.Runtime.SetEditor(new(true, ""), editor.Id, min - 1));
                Fails(() => f.Runtime.SetEditor(new(true, ""), editor.Id, max + 1));
            }
            Assert(f.Memory.Reads == reads && f.Memory.Writes.Count == 0);
        });
        Run("each attribute and level editor changes only its own four bytes once", () =>
        {
            string[] fields = ["er_vigor", "er_mind", "er_endurance", "er_strength", "er_dexterity",
                "er_intelligence", "er_faith", "er_arcane", "er_level"];
            for (var n = 0; n < fields.Length; n++)
            {
                using var f = EditorFixture();
                var state = f.Runtime.Read();
                var id = fields[n];
                var address = id == "er_level" ? Fixture.PlayerData + 0x68 : vigor + n * 4;
                var maximum = id == "er_level" ? 713 : 99;
                Assert(state.ExtraValues![Key(id)] == (id == "er_level" ? "50" : (10 + n).ToString()));
                state = f.Runtime.SetEditor(state, id, maximum);
                Assert(state.ExtraValues![Key(id)] == maximum.ToString());
                Assert(f.Memory.Int(address) == maximum);
                f.Runtime.SetEditor(state, id, maximum);
                Assert(f.Memory.Writes.Count == 1);
                f.Runtime.SetEditor(state, id, 1);
                Assert(f.Memory.Int(address) == 1 && f.Memory.Writes.Count == 2);
                Assert(f.Memory.Writes.All(write => write.Address == address && write.Bytes.Length == 4));
            }
        });
        Run("invalid stats are isolated and nonlocal character data rejects edits", () =>
        {
            using var f = EditorFixture();
            f.Memory.Int(vigor, 100);
            f.Memory.Int(Fixture.PlayerData + 0x68, 0);
            f.Memory.Int(balance, -1);
            var state = f.Runtime.Read();
            Assert(state.Ready && !state.ExtraValues!.ContainsKey(Key("er_vigor")) && !state.ExtraValues.ContainsKey(Key("er_level")));
            Fails(() => f.Runtime.SetEditor(state, "er_vigor", 40));
            Fails(() => f.Runtime.SetEditor(state, "er_level", 50));
            f.Runtime.SetEditor(state, "er_mind", 45);
            Assert(f.Memory.Writes.Single().Address == vigor + 4);
            f.Memory.Int(Fixture.PlayerData + 0xD0, 1);
            Fails(() => f.Runtime.SetEditor(state, "er_mind", 60));
            f.Runtime.SetEditor(state, "er_speed", 150);
            Assert(f.Memory.Writes.Count == 2 && f.Memory.Writes.Last().Address == speed);
        });
        Run("animation speed uses the player's float multiplier and 100 percent restores normal speed", () =>
        {
            using var f = EditorFixture();
            var state = f.Runtime.Read();
            foreach (var percent in new[] { 50, 131, 200, 100 })
            {
                state = f.Runtime.SetEditor(state, "er_speed", percent);
                Assert(BitConverter.Int32BitsToSingle(f.Memory.Int(speed)) == percent / 100f);
                Assert(state.ExtraValues![Key("er_speed")] == percent.ToString());
            }
            Assert(f.Memory.Writes.Count == 4 && f.Memory.Writes.All(w => w.Address == speed && w.Bytes.Length == 4));
        });
        Run("unowned, missing and malformed animation data block only speed", () =>
        {
            using var f = EditorFixture();
            foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, -1f, 0f, 1000f })
            {
                f.Memory.Put(speed, BitConverter.GetBytes(invalid));
                var state = f.Runtime.Read();
                Assert(!state.ExtraValues!.ContainsKey(Key("er_speed")));
                Fails(() => f.Runtime.SetEditor(state, "er_speed", 150));
            }
            f.Memory.Put(speed, BitConverter.GetBytes(1f));
            f.Memory.Ptr(behavior + 8, Fixture.Player + 8);
            Fails(() => f.Runtime.SetEditor(f.Runtime.Read(), "er_speed", 150));
            f.Memory.Ptr(Fixture.Modules + 0x28, 0);
            Fails(() => f.Runtime.SetEditor(f.Runtime.Read(), "er_speed", 150));
            f.Runtime.SetEditor(f.Runtime.Read(), "er_vigor", 70);
            Assert(f.Memory.Writes.Single().Address == vigor);
        });
        Run("add runes checks the observed balance and cap without touching lifetime runes", () =>
        {
            using var f = EditorFixture();
            var state = f.Runtime.Read();
            Assert(!state.ExtraValues!.ContainsKey(Key("er_add_runes")));
            Fails(() => f.Runtime.SetEditor(state, "er_add_runes", 999_999_000));
            var result = f.Runtime.SetEditor(state, "er_add_runes", 1);
            Assert(result.Runes == 1001);
            Fails(() => f.Runtime.SetEditor(state, "er_add_runes", 1));
            result = f.Runtime.SetEditor(result, "er_add_runes", 999_998_998);
            Assert(result.Runes == 999_999_999);
            Fails(() => f.Runtime.SetEditor(result, "er_add_runes", 1));
            Assert(f.Memory.Writes.Count == 2 && f.Memory.Writes.All(w => w.Address == balance && w.Bytes.Length == 4));
            Assert(f.Memory.Int(Fixture.PlayerData + 0x70) == 654321);
        });
        Run("last-moment changes to the selected field, owner or offline session prevent edits", () =>
        {
            (string Id, int Value, Action<Fixture> Change)[] cases =
            [
                ("er_add_runes", 1, f => f.Memory.Int(balance, 2000)),
                ("er_vigor", 45, f => f.Memory.Int(vigor, 12)),
                ("er_level", 51, f => f.Memory.Ptr(Fixture.Manager + 8, 0)),
                ("er_speed", 175, f => f.Memory.Ptr(behavior + 8, Fixture.Player + 8)),
                ("er_speed", 150, f => f.Memory.Put(speed, BitConverter.GetBytes(1.1f))),
                ("er_faith", 50, f => f.Memory.Put(Fixture.Game + 0xBC8, [1]))
            ];
            foreach (var (id, value, change) in cases)
            {
                using var f = EditorFixture();
                var state = f.Runtime.Read();
                var checks = 0;
                f.Memory.OnCheck = () => { if (++checks == 2) change(f); };
                Fails(() => f.Runtime.SetEditor(state, id, value));
                Assert(checks == 2 && f.Memory.Writes.Count == 0);
            }
        });
        Run("an unconfirmed grant is reported and never replayed", () =>
        {
            using var f = EditorFixture();
            f.Memory.OnWrite = () => f.Memory.Int(balance, 999);
            Fails(() => f.Runtime.SetEditor(f.Runtime.Read(), "er_add_runes", 1000));
            Assert(f.Runtime.Read().Runes == 999 && f.Memory.Writes.Count == 1);
        });
    }
}
