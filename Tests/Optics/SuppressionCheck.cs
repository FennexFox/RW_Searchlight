using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DirectedSearchlights;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace SearchlightOpticsHarness
{
    /// <summary>What the light does to Combat Extended's suppressability in each situation of issue #30.</summary>
    public sealed class SuppressionCheck : Yard
    {
        private const int Distance = 15;
        private const float Default = 1.5f;
        private StatDef stat;
        private float plain;

        public SuppressionCheck(Game game) { }

        protected override string CaseName => "suppression";

        protected override IEnumerator<int> Run()
        {
            stat = DefDatabase<StatDef>.GetNamed("Suppressability");
            Check(stat.parts?.Count(part => part is StatPart_LitBySearchlight) == 1, "the patch added the part once");
            Check((bool)EnabledField.GetValue(Settings) && (float)MultiplierField.GetValue(Settings) == Default, "the option starts on at 1.5");
            CheckSavedSettings();

            Build(Distance);
            SetSun(0f, 0f, 5000);
            yield return 300;
            Check(Lamp.IsOperating, "the lamp has power");
            EnabledField.SetValue(Settings, false);
            plain = Value(Target);
            Check(plain > 0f && stat.Worker.GetExplanationFinalizePart(StatRequest.For(Target), ToStringNumberSense.Absolute, plain) is string off &&
                !off.Contains(Line), "the option turned off leaves no line in the breakdown");
            EnabledField.SetValue(Settings, true);

            Expect("night, lit", Default);
            Check(Lamp.LockedTarget == null, "the light counts although the pawn is not its target");
            string breakdown = stat.Worker.GetExplanationFinalizePart(StatRequest.For(Target), ToStringNumberSense.Absolute, Value(Target));
            Check(breakdown.Contains(Line + ": x150%"), "the breakdown names the light: " + breakdown);
            foreach (float multiplier in new[] { 1f, 1.25f, 2f, Default })
            {
                MultiplierField.SetValue(Settings, multiplier);
                Expect("night, lit, setting " + multiplier, multiplier);
            }
            CheckGunfire(Default);
            MeasureCost();
            yield return 600;
            Check(Suppression() == 0f, "the light alone does not suppress");

            Target.DeSpawn();
            Check(Mathf.Approximately(Value(Target), plain), "a pawn off the map has the plain value");
            GenSpawn.Spawn(Target, East(Distance), Map);
            yield return 60;
            Expect("night, lit again", Default);

            Thing chunk = GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("ChunkGranite")), East(Distance - 1), Map);
            yield return 60;
            float half = Glow(Target.Position);
            Check(half > 0.2f && half < 0.3f, "a chunk lets half of the light through, found " + half);
            Expect("night, half shaded by a chunk", 1f + half);
            chunk.Destroy(DestroyMode.Vanish);

            Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), East(Distance / 2), Map);
            Thing wallAbove = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), East(Distance / 2, 1), Map);
            Thing wallBelow = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), East(Distance / 2, -1), Map);
            yield return 60;
            Expect("night, behind a wall", 1f);
            foreach (Thing part in new[] { wall, wallAbove, wallBelow }) part.Destroy(DestroyMode.Vanish);

            Building_Searchlight second = SpawnLamp(East(0, 2));
            second.SetMode(SearchlightMode.Fixed);
            second.SetAimCell(East(Distance));
            GenSpawn.Spawn(ThingDefOf.PowerConduit, East(0, 1), Map);
            yield return 300;
            Check(second.IsOperating, "the second lamp has power");
            Expect("night, two lights", Default);
            second.Destroy(DestroyMode.Vanish);

            Thing torch = GenSpawn.Spawn(DefDatabase<ThingDef>.GetNamed("TorchLamp"), East(Distance, 2), Map);
            yield return 120;
            Expect("night, beside a torch", 1f);
            torch.Destroy(DestroyMode.Vanish);
            yield return 60;
            Expect("night, torch removed", Default);

            Target.DeSpawn();
            Pawn friend = SpawnPawn(PawnKindDefOf.Colonist, Faction.OfPlayer, East(Distance));
            yield return 60;
            Check(Glow(friend.Position) > 0.45f, "the friendly pawn is lit");
            float lit = Value(friend);
            EnabledField.SetValue(Settings, false);
            Check(Mathf.Approximately(lit, Value(friend)), "a friendly pawn is not easier to suppress");
            EnabledField.SetValue(Settings, true);
            Write($"night, lit colonist; glow={Glow(friend.Position):F3}; suppressability={lit:F3}, the same with the option off");
            friend.Destroy(DestroyMode.Vanish);
            GenSpawn.Spawn(Target, East(Distance), Map);
            yield return 60;

            var fearless = new Trait(TraitDef.Named("Bravery"), 2, true);
            Target.story.traits.GainTrait(fearless);
            Check(Glow(Target.Position) > 0.45f && Value(Target) == 0f, "a fearless pawn stays immune in the light");
            AddSuppression(20f);
            Check(Suppression() == 0f, "gunfire does not suppress a fearless pawn in the light");
            Write("night, lit, fearless; suppressability=0");
            Target.story.traits.RemoveTrait(fearless);

            Power(false);
            yield return 60;
            Check(!Lamp.IsOperating, "the lamp lost power");
            Expect("night, no power", 1f);
            CheckGunfire(1f);
            Power(true);
            yield return 300;
            Expect("night, power restored", Default);

            SetSun(0.25f, 0.35f, 500);
            yield return 120;
            float sky = Map.skyManager.CurSkyGlow;
            Check(sky > 0.05f && sky < 0.45f, "dusk or dawn, found sky " + sky);
            Expect($"sky {sky:F3}", 1f + 0.5f - sky);

            SetSun(0.9f, 1f, 500);
            yield return 120;
            Check(Map.skyManager.CurSkyGlow > 0.6f, "day, found sky " + Map.skyManager.CurSkyGlow);
            Expect($"sky {Map.skyManager.CurSkyGlow:F3}", 1f);

            // A map can hold things whose own errors do not concern this mod.
            LogMessage error = Log.Messages.FirstOrDefault(message => message.type == LogMessageType.Error &&
                new[] { message.text, message.StackTrace }.Any(text => text != null &&
                    (text.Contains("DirectedSearchlights") || text.Contains("DS_") || text.Contains("Suppressability"))));
            Check(error == null, "no errors about this mod: " + error?.text);
        }

        private static string Line => "DS_LitBySearchlight".Translate();
        private float Value(Pawn pawn) => pawn.GetStatValue(stat);
        private float Suppression() => (float)AccessTools.Property(SuppressionOf(Target).GetType(), "CurrentSuppression").GetValue(SuppressionOf(Target));
        private void AddSuppression(float amount) =>
            AccessTools.Method(SuppressionOf(Target).GetType(), "AddSuppression").Invoke(SuppressionOf(Target), new object[] { amount, Origin });

        private void Expect(string situation, float factor)
        {
            float found = Value(Target) / plain;
            Write($"{situation}; glow={Glow(Target.Position):F3}; multiplier={found:F3}; expected={factor:F3}");
            Check(Mathf.Abs(found - factor) < 0.01f, $"{situation}: expected {factor}, found {found}");
        }

        // Combat Extended doubles the amount after it applies the stat.
        private void CheckGunfire(float factor)
        {
            float before = Suppression();
            AddSuppression(10f);
            float added = Suppression() - before, expected = 10f * 2f * plain * factor;
            Write($"suppression added by one shot of 10; added={added:F2}; expected={expected:F2}");
            Check(Mathf.Abs(added - expected) < 0.1f, "Combat Extended adds more suppression in the light");
        }

        // Combat Extended reads the stat once for each shot near a pawn.
        private void MeasureCost()
        {
            double Read()
            {
                const int Reads = 20000;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < Reads; i++) Value(Target);
                return clock.Elapsed.TotalMilliseconds * 1000.0 / Reads;
            }
            Read();
            double on = Read();
            EnabledField.SetValue(Settings, false);
            Read();
            double off = Read();
            EnabledField.SetValue(Settings, true);
            Write($"cost of one read of the stat; lit={on:F2} us; option off={off:F2} us");
        }

        // The profile starts empty, so this writes only the test's own configuration.
        private static void CheckSavedSettings()
        {
            Mod mod = LoadedModManager.GetMod<SearchlightsMod>();
            EnabledField.SetValue(Settings, false);
            MultiplierField.SetValue(Settings, 1.25f);
            mod.WriteSettings();
            string path = Directory.GetFiles(GenFilePaths.ConfigFolderPath, "Mod_*_SearchlightsMod.xml").Single();
            string saved = File.ReadAllText(path);
            SearchlightSettings Load(string value)
            {
                File.WriteAllText(path, saved.Replace(">1.25<", ">" + value + "<"));
                return LoadedModManager.ReadModSettings<SearchlightSettings>(mod.Content.FolderName, nameof(SearchlightsMod));
            }
            Check(saved.Contains(">1.25<") && !(bool)EnabledField.GetValue(Load("1.25")) && (float)MultiplierField.GetValue(Load("1.25")) == 1.25f,
                "the option and the value survive saving and loading");
            foreach (var (value, expected) in new[] { ("9", 2f), ("0.2", 1f), ("NaN", Default) })
                Check((float)MultiplierField.GetValue(Load(value)) == expected, $"a saved {value} loads as {expected}");
            File.Delete(path);
            EnabledField.SetValue(Settings, true);
            MultiplierField.SetValue(Settings, Default);
            Write("settings; saved and loaded, 9 loads as 2, 0.2 as 1, NaN as 1.5");
        }
    }
}
