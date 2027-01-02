using System;
using UnityEngine;
using Verse;

namespace MoreOrLessRebuff
{
    public class MoreOrLessRebuffMod : Mod
    {
        /// <summary>Null until the game creates the mod and loads its settings, before it loads its defs.</summary>
        public static MoreOrLessRebuffSettings? Settings { get; private set; }

        /// <summary>
        /// This mod's package ID, whose own romance events come first on the settings page. Kept rather than the content
        /// pack: each time the game loads its defs, as after a change of language, it makes new packs for the mods, whose
        /// defs then name the new one, while it keeps this object, made with the first.
        /// </summary>
        internal static string? PackageId { get; private set; }

        public MoreOrLessRebuffMod(ModContentPack content) : base(content)
        {
            PackageId = content.PackageId;
            Settings = GetSettings<MoreOrLessRebuffSettings>();
        }

        /// <summary>The mod's name in Options > Mod options, and the title of its settings window.</summary>
        public override string SettingsCategory() => "MoreOrLessRebuff_SettingsCategory".Translate();

        // The game draws and saves the settings only after the constructor has loaded them.
        private static MoreOrLessRebuffSettings LoadedSettings
        {
            get
            {
                MoreOrLessRebuffSettings? settings = Settings;
                ArgumentNullException.ThrowIfNull(settings);
                return settings;
            }
        }

        public override void DoSettingsWindowContents(Rect inRect) => SettingsWindow.Draw(inRect, LoadedSettings);

        /// <summary>Called when the settings window closes.</summary>
        public override void WriteSettings()
        {
            base.WriteSettings();
            RomanceThoughts.Apply(LoadedSettings);
        }
    }

    /// <summary>
    /// The mod's own def, in 1.7/Defs/MoreOrLessRebuff.xml. It holds nothing: it is there because the game resolves every def
    /// each time it loads them. That is at startup, and again, without restarting, when the player changes language in
    /// the options, which clears every def and loads new ones, or uses dev mode's hot reload, which reads every def again
    /// into the one already loaded. Either way the thoughts from the XML get their values from it again, and the game
    /// doesn't run startup code (<see cref="StaticConstructorOnStartup"/>) a second time. A hot reload leaves alone a
    /// thought the XML doesn't have, as one another mod's code made, so the mod gives every thought the game's own
    /// values back as the reload starts. So this is where the mod learns of each load, without needing Harmony: as the
    /// game reads the def from the XML, early in the load, and as it resolves it, later, when the mod has its settings
    /// applied once the load is done.
    /// </summary>
    public class MoreOrLessRebuffDef : Def
    {
        public override void PostLoad()
        {
            base.PostLoad();
            RomanceThoughts.OnDefRead();
        }

        public override void ResolveReferences()
        {
            base.ResolveReferences();
            RomanceThoughts.QueueOnDefsLoaded();
        }
    }
}
