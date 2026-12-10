namespace BeneathTheVeil.Presentation
{
    /// <summary>
    /// Shared score/Timeline anchors. Initial particle contact acquires the DSP clock at FractureStart;
    /// absorption overlaps the measured fracture score. The original lift curve starts after the blast.
    /// The hum fades after full sky brightness. The later white overlay holds for narrative preparation.
    /// </summary>
    public static class AscentTiming
    {
        /// <summary>The monuments' energy streams: emission starts, then stops so the last motes can arrive.</summary>
        public const float StreamsStart = .5f, StreamsStopEmitting = 4.2f;
        /// <summary>Charge envelope; fracture onset is independently triggered by the first meaningful particle wave.</summary>
        public const float ChargeStart = 1f, Absorbed = 7.5f;
        public const float FractureStart = 2.5f; // Score anchor; actual initial contact acquires the DSP clock.
        /// <summary>Continuous dramatic rumble starts after the initial contact/fractures, without early impact jolts.</summary>
        public const float RumbleIn = FractureStart + 1.35f, RumbleBuild = FractureStart + 2.4f;
        public static float Burst => FractureStart + (RecordedFractureScore.Current != null ? RecordedFractureScore.Current.ExplosionTime : 4.325f);
        public static float LiftStart => Burst + .5f;
        public static float Settled => LiftStart + 1.5f;
        /// <summary>The lift reaches the crown this long after it starts (unchanged ascent speed).</summary>
        public const float LiftDuration = 9.5f;
        public static float WhiteStart => LiftStart + 12f;
        public static float WhiteEnd => WhiteStart + 3f;
        public static float HumHold => RecordedFractureScore.Current!=null ? RecordedFractureScore.Current.humWhiteHold : .5f;
        public static float HumFade => RecordedFractureScore.Current!=null ? RecordedFractureScore.Current.humFadeDuration : 1f;
        public static float EndingWhiteHold => RecordedFractureScore.Current!=null ? RecordedFractureScore.Current.endingWhiteHold : 2;
        public static float EndingWhiteFade => RecordedFractureScore.Current!=null ? RecordedFractureScore.Current.endingWhiteFade : 1;
        public static float Duration => WhiteEnd + EndingWhiteHold;
        /// <summary>the first crack appears, then fractures multiply until the climax; a brief
        /// moment of maximum tension follows before the burst.</summary>
        public static float FirstCrack => FractureStart + .31f;
        public static float SecondCrack => FractureStart + .4f;
        public static float Climax => Burst - .6f;
        public static float Tension => Burst - .08f;
        /// <summary>the earthquake fades out over this long after liftoff (and with altitude).</summary>
        public const float QuakeFade = 4.5f;
        /// <summary>the seal above Floor 01 dissolves over this window, revealing the light before the
        /// rising structure arrives (it reaches the crown at LiftStart + LiftDuration).</summary>
        public static float SealDissolveStart => LiftStart + 2.5f;
        public static float SealDissolveEnd => LiftStart + 6.5f;
    }
}
