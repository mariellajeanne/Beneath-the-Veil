using System;
using System.Linq;
using BeneathTheVeil.Data;
using BeneathTheVeil.EditorTools;
using NUnit.Framework;
using UnityEditor;

namespace BeneathTheVeil.Tests
{
    public class KnowledgeTests
    {
        private static InscriptionClaim Claim(string fact, bool polarity) => new InscriptionClaim { fact = fact, polarity = polarity, text = fact };

        [Test] public void InitialState_ContainsNoHiddenAnswers()
        {
            var knowledge = new KnowledgeDatabase();
            Assert.That(knowledge.Visited, Is.Empty);
            Assert.That(knowledge.Inscriptions, Is.Empty);
            for (int f=1; f<=20; f++)
            {
                Assert.That(knowledge.Identity(f), Is.EqualTo(KnowledgeState.Unknown));
                Assert.That(knowledge.Value($"g:{f}"), Is.Null);
                Assert.That(knowledge.KnownGem(f), Is.Null);
                Assert.That(knowledge.Outgoing(f), Is.Empty);
            }
        }

        [Test] public void ReadClaims_AreUnverifiedUntilEvidenceAnchorsThem()
        {
            var knowledge = new KnowledgeDatabase();
            knowledge.Read(1, new[] { Claim("g:2",true), Claim("e:16:4",false) });
            Assert.That(knowledge.Identity(1), Is.EqualTo(KnowledgeState.Unknown));
            Assert.That(knowledge.Value("e:16:4"), Is.Null);
            knowledge.Observe("g:2",false,"Revealed empty Wisdom Area.");
            Assert.That(knowledge.Identity(1), Is.EqualTo(KnowledgeState.ConfirmedNight));
            Assert.That(knowledge.Value("e:16:4"), Is.True);
            Assert.That(knowledge.Evidence("i:1").kind, Is.EqualTo(EvidenceKind.Inferred));
            Assert.That(knowledge.Visited, Is.Empty);
        }

        [Test] public void NegativeRouteClaim_NeverBecomesAPositiveEdge()
        {
            var knowledge = new KnowledgeDatabase();
            knowledge.Read(5,new[] {Claim("e:15:7",false)});
            knowledge.Observe("i:5",true,"Test Light evidence.");
            Assert.That(knowledge.Value("e:15:7"),Is.False);
            Assert.That(knowledge.Outgoing(15).Contains(7),Is.False);
        }

        [Test] public void UnanchoredIdentityCycle_DoesNotInventTruth()
        {
            var knowledge = new KnowledgeDatabase();
            knowledge.Read(4,new[] {Claim("i:17",true)});
            knowledge.Read(17,new[] {Claim("i:4",true)});
            Assert.That(knowledge.Value("i:4"), Is.Null);
            Assert.That(knowledge.Value("i:17"), Is.Null);
            knowledge.Observe("i:17",true,"Direct elixir observation.");
            Assert.That(knowledge.Value("i:4"),Is.True);
        }

        [Test] public void IdentityDoesNotRevealUnreadClaims()
        {
            var knowledge = new KnowledgeDatabase();
            knowledge.Observe("i:2",true,"Drink.");
            Assert.That(knowledge.Inscriptions,Is.Empty);
            Assert.That(knowledge.Value("n:18:Ruby"),Is.Null);
            Assert.That(knowledge.Visited,Is.Empty);
        }

        [Test] public void FalseNamedLocation_DoesNotImplyAbsence()
        {
            var knowledge = new KnowledgeDatabase();
            knowledge.Observe("n:3:Ruby",false,"Excluded Ruby.");
            Assert.That(knowledge.Value("g:3"),Is.Null);
            knowledge.Observe("g:3",true,"Anonymous presence.");
            Assert.That(knowledge.KnownGem(3),Is.Null);
        }

        [Test] public void SixPresenceRule_EliminatesOtherFloorsWithoutReadingOrVisiting()
        {
            var knowledge = new KnowledgeDatabase();
            foreach(int floor in new[] {1,4,5,13,18,19}) knowledge.Observe($"g:{floor}",true,"Anonymous presence.");
            Assert.That(knowledge.Value("g:2"),Is.False);
            Assert.That(knowledge.KnownGem(1),Is.Null);
            Assert.That(knowledge.Visited,Is.Empty);
        }

        [Test] public void NamedUniqueness_ResolvesAnonymousPresenceOnlyWhenForced()
        {
            var knowledge = new KnowledgeDatabase();
            knowledge.Observe("g:5",true,"Anonymous presence.");
            int[] locations = {1,4,13,18,19};
            string[] names = {"Amber","Diamond","Malachite","Ruby","Sapphire"};
            for(int i=0;i<names.Length;i++) knowledge.Observe($"n:{locations[i]}:{names[i]}",true,"Opened chest.");
            Assert.That(knowledge.KnownGem(5),Is.EqualTo("Emerald"));
            Assert.That(knowledge.Evidence("n:5:Emerald").kind,Is.EqualTo(EvidenceKind.Inferred));
        }

        [Test] public void ContradictionsAreReported_AndFactsAreNotOverwritten()
        {
            var knowledge = new KnowledgeDatabase();
            knowledge.Observe("i:1",false,"Observed Night.");
            Assert.Throws<InvalidOperationException>(()=>knowledge.Observe("i:1",true,"Erroneous evidence."));
            Assert.That(knowledge.Value("i:1"),Is.False);
        }

        [Test] public void ObservedRoutesAndIdentity_PropagateAcrossMultipleReadFloors()
        {
            var knowledge = new KnowledgeDatabase();
            knowledge.Read(1,new[] {Claim("e:16:4",false)});
            knowledge.Read(2,new[] {Claim("i:1",false), Claim("n:18:Ruby",true)});
            knowledge.ObserveRoutes(16,new[] {7,4,15});
            Assert.That(knowledge.Value("i:1"),Is.False);
            Assert.That(knowledge.Value("i:2"),Is.True);
            Assert.That(knowledge.KnownGem(18),Is.EqualTo("Ruby"));
        }

        [Test] public void AuthoritativeConfiguration_AllFortyClaimsHaveTheRequiredTruthValues()
        {
            GameRules rules = AssetDatabase.LoadAssetAtPath<GameRules>(ProductionInstaller.RulesPath);
            Assert.That(rules.floors.Length,Is.EqualTo(21));
            Assert.That(rules.startingVitality,Is.EqualTo(100)); Assert.That(rules.maximumVitality,Is.EqualTo(100));
            Assert.That(rules.travelCost,Is.EqualTo(20)); Assert.That(rules.restorativeHealing,Is.EqualTo(40));
            Assert.That(rules.poisonDamage,Is.EqualTo(30)); Assert.That(rules.throwRange,Is.EqualTo(1));
            int count=0;
            foreach(FloorDefinition floor in rules.floors)
            {
                Assert.That(floor.destinations.Distinct().Count(),Is.EqualTo(3));
                Assert.That(floor.claims.Length,Is.EqualTo(floor.floor==21?0:2));
                foreach(InscriptionClaim claim in floor.claims)
                {
                    string[] key=claim.fact.Split(':'); int target=int.Parse(key[1]);
                    FloorDefinition subject=rules.Floor(target);
                    bool fact=key[0]=="g" ? !string.IsNullOrEmpty(subject.gemstone) : key[0]=="n" ? subject.gemstone==key[2] : key[0]=="i" ? subject.identity=="Light" : subject.destinations.Contains(int.Parse(key[2]));
                    Assert.That(fact==claim.polarity,Is.EqualTo(floor.identity=="Light"),$"Floor {floor.floor}: {claim.text}");
                    count++;
                }
            }
            Assert.That(count,Is.EqualTo(40));
        }

        [Test] public void BalancedInscriptionTypes_KeepTutorialAndMixBothSlots()
        {
            GameRules rules = AssetDatabase.LoadAssetAtPath<GameRules>(ProductionInstaller.RulesPath);
            var ordinary = rules.floors.Where(f => f.floor <= 20).ToArray();
            foreach (string type in new[] { "g:", "n:", "e:", "i:" })
            {
                Assert.That(ordinary.SelectMany(f => f.claims).Count(c => c.fact.StartsWith(type)), Is.EqualTo(10));
                Assert.That(ordinary.Count(f => f.claims[0].fact.StartsWith(type)), Is.EqualTo(5));
                Assert.That(ordinary.Count(f => f.claims[1].fact.StartsWith(type)), Is.EqualTo(5));
            }
            Assert.That(ordinary.Count(f => f.claims.Any(c => c.fact.StartsWith("g:") &&
                Math.Abs(int.Parse(c.fact.Split(':')[1]) - f.floor) == 1)), Is.EqualTo(3));
            Assert.That(rules.Floor(1).claims[0].fact, Is.EqualTo("g:2"));
            Assert.That(rules.Floor(1).claims[0].polarity, Is.True);
            Assert.That(rules.Floor(1).claims[1].fact, Is.EqualTo("e:16:4"));
            Assert.That(rules.Floor(1).claims[1].polarity, Is.False);
        }

        [Test] public void BalancedInscriptionEvidence_RoutesAloneCannotResolveEveryIdentity()
        {
            GameRules rules = AssetDatabase.LoadAssetAtPath<GameRules>(ProductionInstaller.RulesPath);
            var knowledge = new KnowledgeDatabase();
            foreach (FloorDefinition floor in rules.floors)
                knowledge.ObserveRoutes(floor.floor, floor.destinations);
            foreach (FloorDefinition floor in rules.floors.Where(f => f.floor <= 20))
                knowledge.Read(floor.floor, floor.claims);
            Assert.That(Enumerable.Range(1, 20).Where(f => knowledge.Identity(f) == KnowledgeState.Unknown),
                Is.EquivalentTo(new[] { 3, 4, 8, 12, 14, 16, 18 }));
        }

        [Test] public void BalancedInscriptionEvidence_EarlyDeductionsIdentifySafeHealingAndRemoteGems()
        {
            GameRules rules = AssetDatabase.LoadAssetAtPath<GameRules>(ProductionInstaller.RulesPath);
            var knowledge = new KnowledgeDatabase();
            knowledge.Read(1, rules.Floor(1).claims);
            knowledge.ObserveRoutes(1, rules.Floor(1).destinations);
            knowledge.Observe("g:2", false, "Tutorial veil observation.");
            knowledge.Read(11, rules.Floor(11).claims);
            Assert.That(knowledge.Identity(11), Is.EqualTo(KnowledgeState.ConfirmedLight));
            Assert.That(knowledge.KnownGem(19), Is.EqualTo("Sapphire"));
            knowledge.Read(9, rules.Floor(9).claims);
            Assert.That(knowledge.Identity(9), Is.EqualTo(KnowledgeState.ConfirmedNight));
            knowledge.Read(2, rules.Floor(2).claims);
            Assert.That(knowledge.Identity(2), Is.EqualTo(KnowledgeState.ConfirmedLight));
            Assert.That(knowledge.KnownGem(18), Is.EqualTo("Ruby"));
            Assert.That(knowledge.Visited, Is.Empty, "Deductions do not grant visits.");
        }
    }
}
