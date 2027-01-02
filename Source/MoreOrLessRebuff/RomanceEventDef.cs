using Verse;

namespace MoreOrLessRebuff
{
    /// <summary>
    /// A romance event on the settings page: the thoughts a colonist gets from it, whose limits, strengths and durations
    /// the page sets. More or Less Rebuff declares its own nine, six penalties and three buffs, in
    /// 1.7/Defs/RomanceEventDefs.xml; another mod can declare more, or change or remove these with a patch. See "For mod
    /// authors" in the README.
    /// </summary>
    /// <remarks>
    /// The <c>defName</c> names the event's limits, strengths and durations in the settings file, so it must stay the
    /// same from one version to the next; another mod's should start with something of its own, such as its name. The
    /// <c>label</c> is the event's name on the page, and the <c>description</c>, if any, starts its tooltip. Both can
    /// be translated as any def's can, and so can the two notes.
    /// The fields are read from XML; code reads them through the properties.
    /// </remarks>
    public class RomanceEventDef : Def
    {
        // Filled from XML by the game, by name, which C# and Rider can't see: so the fields can't be `readonly` or `const`,
        // nor the properties auto-properties, whose fields have other names.
        // ReSharper disable ConvertToConstant.Local, FieldCanBeMadeReadOnly.Local, ConvertToAutoProperty
#pragma warning disable CS0649
        private string? moodThought;
        private string? opinionThought;
        private bool buff;
        [MustTranslate]
        private string? moodLimitNote;
        [MustTranslate]
        private string? opinionLimitNote;
#pragma warning restore CS0649
        private int defaultMoodLimit = MoreOrLessRebuffSettings.Vanilla;
        private int defaultOpinionLimit = MoreOrLessRebuffSettings.Vanilla;

        /// <summary>
        /// The <c>defName</c> of the mood thought the event gives, whose <see cref="RimWorld.ThoughtDef.stackLimit"/> the page
        /// sets: how many a colonist can have at once, from anyone. Null if it gives none.
        /// </summary>
        public string? MoodThought => moodThought;

        /// <summary>
        /// The <c>defName</c> of the opinion thought the event gives, whose
        /// <see cref="RimWorld.ThoughtDef.stackLimitForSameOtherPawn"/> the page sets: how many a colonist can have about
        /// the same person. Null if it gives none.
        /// </summary>
        public string? OpinionThought => opinionThought;

        /// <summary>
        /// The mood limit for a player who hasn't changed it: <see cref="MoreOrLessRebuffSettings.Vanilla"/> (-1, the default)
        /// to follow the game, or 0 and up.
        /// </summary>
        public int DefaultMoodLimit => defaultMoodLimit;

        /// <summary>The opinion limit for a player who hasn't changed it, as <see cref="DefaultMoodLimit"/>.</summary>
        public int DefaultOpinionLimit => defaultOpinionLimit;

        /// <summary>
        /// Whether the event is a buff, which the page has on its Buffs tab, with that tab's wording and Vanilla button; or
        /// a penalty (the default), on its Rebuffs tab, which the presets set.
        /// </summary>
        public bool Buff => buff;

        /// <summary>
        /// What a player should know about the event's mood limit in particular, which its tooltip adds after the game's
        /// own; null if there is nothing.
        /// </summary>
        public string? MoodLimitNote => moodLimitNote;

        /// <summary>The same for the event's opinion limit, as <see cref="MoodLimitNote"/>.</summary>
        public string? OpinionLimitNote => opinionLimitNote;
        // ReSharper restore ConvertToConstant.Local, FieldCanBeMadeReadOnly.Local, ConvertToAutoProperty
    }
}
