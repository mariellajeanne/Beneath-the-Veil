using System.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using BeneathTheVeil.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BeneathTheVeil.Tests
{
    public partial class ProductionGameplayTests
    {
        private static string HelpPlain(string rich) => Regex.Replace(rich, "<[^>]+>", "").Trim();

        [UnityTest, Timeout(180000)]
        public IEnumerator HowToPlay_ChaptersPreserveTextNavigateScrollAndReturn()
        {
            // The approved Markdown is the source: every paragraph appears, word for word, in its chapter.
            string md = System.IO.File.ReadAllText("Design/Beneath_the_Veil_How_to_Play.md").Replace("\r\n", "\n");
            var chapters = Regex.Split(md, "^## ", RegexOptions.Multiline).Skip(1).ToArray();
            Assert.That(chapters.Length, Is.EqualTo(8));
            Assert.That(md, Does.Contain("# " + HowToPlayText.Title).And.Contain("*" + HowToPlayText.Tagline + "*"));

            game.Interface.Pause(); yield return null;
            Click("Help"); yield return null; yield return null;
            Assert.That(game.Interface.CurrentScreen, Is.EqualTo("help"));
            Assert.That(Time.timeScale, Is.Zero, "Play stays paused while reading.");
            int vitality = game.Vitality, floor = game.CurrentFloor;

            var layoutProblems=new System.Collections.Generic.List<string>();
            for (int c = 0; c < GameInterface.HelpChapterCount; c++)
            {
                game.Interface.ShowHelpChapter(c); yield return null; yield return null;
                Assert.That(game.Interface.HelpChapter, Is.EqualTo(c));
                var texts = game.Interface.GetComponentsInChildren<TMP_Text>().Select(t => HelpPlain(t.text)).ToList();
                Assert.That(texts, Does.Contain(GameInterface.HelpChapterTitles[c]), "Chapter heading.");
                Assert.That(texts.Any(t => t == $"{c + 1:00} / 09"), Is.True, "Counter.");
                if (c < 8)
                {
                    string[] title = chapters[c].Split('\n');
                    Assert.That(title[0].Trim(), Is.EqualTo(GameInterface.HelpChapterTitles[c]), "Chapter order follows the Markdown.");
                    var paragraphs = string.Join("\n", title.Skip(1)).Split(new[] { "\n\n" }, System.StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
                    for (int i = 0; i < paragraphs.Length; i++)
                    {
                        if (paragraphs[i].StartsWith("|"))
                        {
                            foreach (string cell in new[] { "Both inscriptions tell the truth.", "Both inscriptions lie.", "Drinking its elixir heals you (+40 HP).", "Drinking its elixir poisons you (−30 HP).", "LIGHT FLOORS", "NIGHT FLOORS" })
                                Assert.That(texts, Does.Contain(cell), "Comparison panels carry the table.");
                            continue;
                        }
                        string expected = paragraphs[i].Replace("**", "").Replace("*", "");
                        Assert.That(texts, Does.Contain(expected), $"Chapter {c + 1}, paragraph {i + 1} appears verbatim.");
                        Assert.That(game.Interface.HelpPlacedParagraphs, Does.Contain(i));
                    }
                }
                // Long chapters scroll with a visible bar; the scroll starts at the top.
                var scroll = game.Interface.HelpScroll;
                if(c<8)
                {
                    var renderedParagraphs=scroll.content.GetComponentsInChildren<TMP_Text>().Where(t=>Regex.IsMatch(t.name,@"^Paragraph \d{2}$")).Select(t=>t.name).ToArray();
                    var expectedParagraphs=Enumerable.Range(0,HowToPlayText.Paragraphs[c].Length).Where(i=>HowToPlayText.Paragraphs[c][i]!="[TABLE]").Select(i=>$"Paragraph {i+1:00}").ToArray();
                    Assert.That(renderedParagraphs,Is.EquivalentTo(expectedParagraphs),$"Chapter {c+1}: each narrative paragraph is rendered once.");
                    Assert.That(renderedParagraphs.Distinct().Count(),Is.EqualTo(renderedParagraphs.Length),$"Chapter {c+1}: no duplicate paragraphs.");
                }
                if(c==1 || c==3 || c==4 || c==5 || c==6)
                {
                    scroll.verticalNormalizedPosition=0f;
                    yield return null;
                    if(scroll.content.rect.height>scroll.viewport.rect.height+2)
                        Assert.That(scroll.verticalNormalizedPosition,Is.EqualTo(0f).Within(.01f),$"Chapter {c+1}: reached the bottom.");
                    Assert.That(scroll.content.GetComponentsInChildren<TMP_Text>(true).Any(t=>t.name=="Current gameplay reference"),Is.False,$"Chapter {c+1}: no appended instructional note.");
                    Capture($"HowToPlayBottom{c+1:00}",1280,720);
                    scroll.verticalNormalizedPosition=1f;
                    yield return null;
                }
                Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(1f).Within(.001f), "Opens at the top.");
                Capture($"HowToPlay{c + 1:00}", 1280, 720);
                Capture($"HelpFinal{c + 1:00}",960,540);Capture($"HelpFinal{c + 1:00}",1920,1200);
                foreach(var text in scroll.content.GetComponentsInChildren<TMP_Text>())
                {
                    text.ForceMeshUpdate();
                    if(text.isTextOverflowing)layoutProblems.Add($"Chapter {c+1}: {text.name} ({text.text}) exceeds {text.rectTransform.rect.size}.");
                }
                foreach(var icon in scroll.content.GetComponentsInChildren<RectTransform>().Where(r=>(r.name=="sun icon" || r.name=="moon icon") && r.parent.name.EndsWith("floors panel")))
                {
                    var glow=icon.GetComponentsInChildren<Image>().FirstOrDefault(i=>i.name.Contains("glow"));
                    Assert.That(glow,Is.Not.Null,"Comparison glow belongs to its icon.");
                    Assert.That(Vector3.Distance(glow.rectTransform.TransformPoint(glow.rectTransform.rect.center),icon.TransformPoint(icon.rect.center)),Is.LessThan(.1f),"Glow and icon share their exact center at every scale.");
                }
                foreach(var image in scroll.content.GetComponentsInChildren<RawImage>())
                {
                    Assert.That(image.texture,Is.Not.Null,"Every illustration is present.");
                    float source=image.texture.width*image.uvRect.width/(image.texture.height*image.uvRect.height);
                    Assert.That(source,Is.EqualTo(image.rectTransform.rect.width/image.rectTransform.rect.height).Within(.015f),$"{image.name}: no stretching.");
                }
                foreach(var box in scroll.content.GetComponentsInChildren<RectTransform>().Where(r=>r.name=="Highlight"))
                {
                    var frame=(RectTransform)box.parent;
                    Assert.That(box.anchoredPosition.x,Is.GreaterThanOrEqualTo(0));
                    Assert.That(-box.anchoredPosition.y,Is.GreaterThanOrEqualTo(0));
                    Assert.That(box.anchoredPosition.x+box.rect.width,Is.LessThanOrEqualTo(frame.rect.width+.5f));
                    Assert.That(-box.anchoredPosition.y+box.rect.height,Is.LessThanOrEqualTo(frame.rect.height+.5f));
                }
                if (scroll.content.rect.height > scroll.viewport.rect.height + 2)
                {
                    Assert.That(scroll.verticalScrollbar != null && scroll.verticalScrollbar.gameObject.activeInHierarchy, Is.True, "Visible scrollbar.");
                    for (int part = 1; part <= 3; part++)
                    {
                        scroll.verticalNormalizedPosition = 1 - part / 3f; yield return null;
                        Capture($"HowToPlay{c + 1:00}_{part}", 1280, 720);
                    }
                }
                // Nothing in the page spills beyond the content width.
                foreach (var r in scroll.content.GetComponentsInChildren<RectTransform>().Where(r => r.parent == scroll.content))
                    Assert.That(r.anchoredPosition.x + r.rect.width, Is.LessThanOrEqualTo(scroll.content.rect.width + 1), r.name + " fits the page width.");
            }

            Assert.That(layoutProblems,Is.Empty,string.Join("\n",layoutProblems));
            // Stationary navigation: Previous / Next and the chapter list; scrolling resets on change.
            game.Interface.ShowHelpChapter(4); yield return null;
            game.Interface.HelpScroll.verticalNormalizedPosition = .2f;
            Click("Next chapter"); yield return null;
            Assert.That(game.Interface.HelpChapter, Is.EqualTo(5));
            Assert.That(game.Interface.HelpScroll.verticalNormalizedPosition, Is.EqualTo(1f).Within(.001f), "Scroll reset.");
            Click("Previous chapter"); yield return null;
            Assert.That(game.Interface.HelpChapter, Is.EqualTo(4));
            Click("Help chapter 09"); yield return null;
            Assert.That(game.Interface.HelpChapter, Is.EqualTo(8), "Any chapter directly.");
            Assert.That(game.Interface.GetComponentsInChildren<Button>().First(b => b.name == "Next chapter").interactable, Is.False);
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains("LMB") || t.text.Contains("RMB")), Is.False);

            Click("Back"); yield return null;
            Assert.That(game.Interface.CurrentScreen, Is.EqualTo("pause"), "Back returns to the pause menu.");
            Assert.That(game.Vitality, Is.EqualTo(vitality)); Assert.That(game.CurrentFloor, Is.EqualTo(floor));
            game.Interface.Close(); yield return null;

            game.Interface.MainMenu(); yield return null; yield return new WaitForSecondsRealtime(.2f);
            Click("How to play"); yield return null;
            Assert.That(game.Interface.CurrentScreen, Is.EqualTo("help"));
            Click("Back"); yield return null;
            Assert.That(game.Interface.CurrentScreen, Is.EqualTo("main"), "Back returns to the title screen.");
        }
    }
}
