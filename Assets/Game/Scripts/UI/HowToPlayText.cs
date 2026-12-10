// Generated from Design/Beneath_the_Veil_How_to_Play.md (the approved How to Play text). Do not edit the wording here:
// change the Markdown and regenerate, so the two stay identical. Markdown emphasis is converted to TMP rich text
// (**bold** → <b>, *italic* → <i>); "[TABLE]" marks where the Light / Night comparison table stands.
namespace BeneathTheVeil.UI
{
    public static class HowToPlayText
    {
        public const string Title = "BENEATH THE VEIL", Tagline = "Not everything speaks the truth.";
        public static readonly string[] Chapters = { "The Awakening", "Every Journey Has a Price", "A Tower of Truths and Lies", "To Drink or Not to Drink", "Pierce the Wisdom Veil", "Restore What Lies Hidden", "Knowledge Is Your Greatest Tool", "Beyond the Veil" };
        public static readonly string[][] Paragraphs =
        {
            new[]
            {
                "You awaken… in what appears to be a dungeon.",
                "Where are you? How did you get here? Why can't you remember?",
                "A mysterious voice breaks the silence.",
                "<i>“Explore the 21 floors of this tower. Hidden among them are six gemstones. Use each to restore its sanctuary, and the way back to the waking world will open.”</i>",
                "Sounds simple enough… right?"
            },
            new[]
            {
                "You find yourself inside one of the tower's ring-shaped floors. Through the vast central opening, you can see the floors above and below.",
                "Reaching them, however, is another story.",
                "Each floor's elevator leads to only <b>three specific floors</b>. A path that leads you somewhere may not offer a way back.",
                "You begin with <b>100 HP</b>, and every elevator ride costs you <b>20 HP</b>.",
                "To venture further, you'll need to recover.",
                "Floors 1–20 each hold a single <b>elixir</b>. Half can heal you; the other half can poison you. Without any clues, there's only one way to find out which is which: drink one and risk your HP.",
                "Each elixir can only be used once, and none can be carried between floors.",
                "Imagine returning to a floor, desperately in need of healing, only to remember that you've already consumed its elixir. Perhaps the very elixir you left behind on another floor could have saved your life.",
                "Fear not; elixirs aren't your only hope. Once restored, <b>sanctuaries</b> can fully replenish your HP as often as you need.",
                "Finding these hidden sanctuaries, however, means spending the very HP you're trying to recover.",
                "How will you decide where to go and which elixirs to trust?",
                "Fortunately, luck isn't all you have."
            },
            new[]
            {
                "The voice continues.",
                "<i>“Use the inscriptions as your guides.”</i>",
                "Floors 1–20 each bear two inscriptions. What they say—and what their elixir does—depends on the floor's hidden identity.",
                "[TABLE]",
                "Uncover one truth, and you can trust both inscriptions. Catch one lie, and you've exposed another.",
                "Through <b>logical deduction</b>, a clue on one floor may reveal the secrets of another without you ever setting foot there."
            },
            new[]
            {
                "You're running low on HP. No restored sanctuary is within reach. An unfamiliar elixir stands before you.",
                "Drinking it could grant you two more elevator rides… or cost you your life.",
                "Would you take the risk for an answer, or find another way to uncover the truth?"
            },
            new[]
            {
                "Look through the tower's central opening. On other floors, you'll notice large, glowing shields extending from floor to ceiling, blocking your view of a particular area.",
                "These are <b>Wisdom Veils</b>. Behind each one, a sanctuary may be hiding.",
                "You can break a Wisdom Veil by throwing an elixir at it. Only the veils on the floors directly above and below yours are within throwing range.",
                "Once a veil breaks, you'll see whether a sanctuary lies behind it.",
                "Suppose an inscription on your floor reads:",
                "<i>“The floor below holds a sanctuary.”</i>",
                "You break the veil, only to find nothing behind it.",
                "The inscription lied.",
                "Your floor must be Night. Now you know that its other inscription also lies, and that its elixir would poison you.",
                "The other inscription might even tell you something about a floor you've yet to visit.",
                "Since every gemstone is found on the same floor as its sanctuary, breaking a veil can also help you determine where gemstones are hidden.",
                "Even poisonous elixirs have their uses. Instead of drinking them, you can throw them at Wisdom Veils to uncover more clues.",
                "Remember, though, that throwing an elixir consumes it, just as drinking it does.",
                "What if the elixir you're about to throw could have healed you instead?",
                "<b>Is the discovery worth the sacrifice?</b>"
            },
            new[]
            {
                "Each of the six gemstones lies within a chest, waiting to be returned to its sanctuary on the same floor.",
                "Once restored, the sanctuary becomes your refuge. It fully replenishes your HP and can be revisited at any time. Restoring it, or resting at it again, makes it your checkpoint.",
                "Should your HP run out, you'll return to your latest checkpoint. Your restored sanctuaries and discoveries remain.",
                "<b>You may cheat death only twice.</b> Your third fall marks the end of your journey.",
                "Without a restored sanctuary, even your first fall ends your journey.",
                "With every sanctuary restored, new journeys become possible. Floors that once seemed too distant to explore may no longer be out of reach.",
                "Perhaps taking a detour through a sanctuary is better than heading straight toward your destination.",
                "<i>The shortest path isn't always the wisest.</i>"
            },
            new[]
            {
                "Your <b>Journal</b> remembers the clues you've uncovered, the deductions you've made, and the routes you've discovered.",
                "Let it guide your steps through the tower's mysteries.",
                "An inscription may lead you to an undiscovered sanctuary. A known healing elixir may make a distant floor reachable. A newly restored sanctuary may change your entire route.",
                "As your resources dwindle, may your knowledge carry you further."
            },
            new[]
            {
                "In the depths of the tower, its Heart lies dormant.",
                "Only by restoring all six sanctuaries can you awaken the Tower's Heart on Floor 21.",
                "Perhaps you'll find a way out. Perhaps you'll remember how you got here, why you're here, and what you've left behind.",
                "Can you even trust the voice?",
                "With no answers and no other lead, what choice do you have but to follow it?",
                "<i>Let knowledge guide you where sight cannot.</i>"
            }
        };
        /// <summary>The comparison table: header row, then rows; column 0 Light, column 1 Night.</summary>
        public static readonly string[][] Table =
        {
            new[] { "☀ Light Floors", "☾ Night Floors" },
            new[] { "Both inscriptions tell the truth.", "Both inscriptions lie." },
            new[] { "Drinking its elixir <b>heals</b> you (+40 HP).", "Drinking its elixir <b>poisons</b> you (−30 HP)." }
        };
    }
}
