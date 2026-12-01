using BgLang.Api;
using BgLang.Contracts;
using BgLang.Tests.Shared;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BgLang.Public.Tests;

[TestClass, DoNotParallelize]
public sealed class CopularWordOrderPackageTests
{
    private const string CopularAdjectiveRule = "grammar.agreement.copular_adjective.v1";
    private const string PredicativeNominalRule = "grammar.agreement.predicative_nominal.v1";
    private const string CopularFiniteRule = "grammar.agreement.copular_finite.v1";
    private const string AnalyticFiniteRule = "grammar.agreement.analytic_finite.v1";
    private const string AuxiliaryParticipleRule = "grammar.agreement.auxiliary_active_participle.v1";
    private const string ActiveControllerRule = "grammar.agreement.active_participle_controller.v1";
    private const string ClauseFusionAgreementRule = "clause_fusion_agreement.v1";
    private const string ConditionalLinkKind = "conditional_auxiliary_participle";
    private const string PredicativeMismatchCode = "productive_predicative_agreement_mismatch";

    private static BulgarianLanguageSession session = null!;

    [ClassInitialize]
    public static void Open(TestContext _) => session = GraphStressAcceptance.Open();

    [ClassCleanup]
    public static void Close() => session.Dispose();

    [TestMethod, TestCategory("FullPackage")]
    [DataRow("Биха били готови новите ми ученици.", "Биха били готов новите ми ученици.", "новите ми ученици", "ми", 10, 5, ClauseFusionAgreementRule)]
    [DataRow("Биха били готови новите ни ученици.", "Биха били готов новите ни ученици.", "новите ни ученици", "ни", 10, 5, ClauseFusionAgreementRule)]
    [DataRow("Утре биха били готови новите ми ученици.", "Утре биха били готов новите ми ученици.", "новите ми ученици", "ми", 15, 5, ClauseFusionAgreementRule)]
    [DataRow("Новите ми ученици биха били готови.", "Новите ми ученици биха били готов.", "Новите ми ученици", "ми", 28, 5, ClauseFusionAgreementRule)]
    [DataRow("Готови биха били новите ми ученици.", "Готов биха били новите ми ученици.", "новите ми ученици", "ми", 0, 5, ClauseFusionAgreementRule)]
    [DataRow("Готови са новите и старите ученици.", "Готов са новите и старите ученици.", "новите и старите ученици", "и", 0, 5, ClauseFusionAgreementRule)]
    [DataRow("Новите и старите ученици са готови.", "Новите и старите ученици са готов.", "Новите и старите ученици", "и", 28, 5, CopularAdjectiveRule)]
    [DataRow("Готови са новите и старите ми ученици.", "Готов са новите и старите ми ученици.", "новите и старите ми ученици", "ми", 0, 5, ClauseFusionAgreementRule)]
    [DataRow("Новите и старите ми ученици са готови.", "Новите и старите ми ученици са готов.", "Новите и старите ми ученици", "ми", 31, 5, CopularAdjectiveRule)]
    [DataRow("Биха били готови важните ни писма.", "Биха били готов важните ни писма.", "важните ни писма", "ни", 10, 5, ClauseFusionAgreementRule)]
    public void Bridged_plural_nominal_subjects_keep_copular_agreement_and_original_marker_roles(
        string goodText, string badText, string subject, string marker, int targetStart, int targetLength, string expectedRule)
    {
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            TextAnalysis good = session.AnalyzeText(goodText, false, options, default);
            AssertNoActionableWarnings(good, goodText);
            AssertBridgedSubject(good, subject, marker, options);
            TextAnalysis bad = session.AnalyzeText(badText, false, options, default);
            AssertSinglePredicativeWarning(bad, badText, targetStart, targetLength, expectedRule);
            AssertBridgedSubject(bad, subject, marker, options);
            if (options.IncludeGrammarEvidence)
            {
                Assert.AreEqual(TextGrammarAssessment.Compatible, good.Grammar!.Matches.Single(m => m.RuleId == CopularAdjectiveRule).Assessment);
                Assert.AreEqual(TextGrammarAssessment.Mismatch, bad.Grammar!.Matches.Single(m => m.RuleId == CopularAdjectiveRule).Assessment);
            }
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    [DataRow("Готови са новите и старите ученици.", "")]
    [DataRow("Готов са новите и старите ученици.", "productive_predicative_agreement_mismatch@0:5")]
    [DataRow("Готови е новите и старите ученици.", "productive_morphology_agreement_mismatch@7:1")]
    [DataRow("Готов е новите и старите ученици.", "productive_predicative_agreement_mismatch@0:5|productive_morphology_agreement_mismatch@6:1")]
    public void Coordinated_plural_subject_mutations_separate_finite_and_adjective_conflicts(string text, string expected)
    {
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            TextAnalysis analysis = session.AnalyzeText(text, false, options, default);
            CollectionAssert.AreEqual(expected.Length == 0 ? [] : expected.Split('|'), analysis.Diagnostics
                .Where(d => IsActionablePackageWarning(d.Code)).Select(d => $"{d.Code}@{d.Start}:{d.Length}").ToArray(), text);
            AssertBridgedSubject(analysis, "новите и старите ученици", "и", options);
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    [DataRow("Биха ми били готови новите ученици.")]
    [DataRow("Биха ги били новите ученици.")]
    [DataRow("Готови са ми новите ученици.")]
    [DataRow("Биха били готов новите ми ми ученици.")]
    [DataRow("Готови са новите и ученици.")]
    [DataRow("Готови са новите и старите.")]
    [DataRow("Готови са новите ученици и старите учители.")]
    [DataRow("Готов е новият учител и старата ученичка.")]
    [DataRow("Биха били готов новите ми ученици и старите ти учители.")]
    [DataRow("Биха били готов новите ми ученици от Варна.")]
    [DataRow("Готова е новата Мария.")]
    [DataRow("Готови са синята и бялата кола.")]
    [DataRow("Синята и бялата кола са готови.")]
    [DataRow("Готови са новият и старият ученик.")]
    public void Bridged_subject_boundaries_preserve_ambiguity_and_unowned_controls(string text)
    {
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            TextAnalysis analysis = session.AnalyzeText(text, false, options, default);
            AssertInventoryAndSourceUnchanged(analysis, text);
            Assert.IsFalse(analysis.Diagnostics.Any(d => d.Code == PredicativeMismatchCode && d.RuleId == ClauseFusionAgreementRule), text);
            if (options.IncludeGrammarEvidence)
            {
                Assert.IsFalse(analysis.Grammar!.Matches.Any(m => m.RuleId == CopularAdjectiveRule &&
                    m.Assessment == TextGrammarAssessment.Mismatch), text);
                if (text == "Синята и бялата кола са готови.")
                    Assert.IsFalse(analysis.Grammar.Matches.Any(m => m.RuleId == CopularAdjectiveRule),
                        "This canonical §24.2 surface remains outside the owned copular frame.");
            }
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    public void Shared_singular_head_keeps_reachable_coordinated_reference_number_unresolved()
    {
        foreach (string text in new[] { "Новата и старата книга са интересни.", "Новата и старата книга е интересна." })
        {
            TextAnalysis analysis = session.AnalyzeText(text, false, new() { IncludeGrammarEvidence = true }, default);
            AssertInventoryAndSourceUnchanged(analysis, text);
            AssertNoActionableWarnings(analysis, text);
            TextGrammarMatch match = analysis.Grammar!.Matches.Single(m => m.RuleId == CopularAdjectiveRule);
            Assert.AreEqual(TextGrammarAssessment.Ambiguous, match.Assessment, text);
            Assert.AreEqual("coordinated_subject_number_unresolved", match.Reason, text);
            Assert.IsEmpty(match.Repairs, text);
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    [DataRow("Важен са личните ни документи.", "Важни са личните ни документи.", "личните ни документи", "ни", "Важен", "важен", "важа")]
    [DataRow("Важен са националните и местните референдуми.", "Важни са националните и местните референдуми.", "националните и местните референдуми", "и", "Важен", "важен", "важа")]
    [DataRow("Подготвен са новите ми ученици.", "Подготвени са новите ми ученици.", "новите ми ученици", "ми", "Подготвен", "подготвен", "подготвя")]
    [DataRow("Новите ми ученици са подготвен.", "Новите ми ученици са подготвени.", "Новите ми ученици", "ми", "подготвен", "подготвен", "подготвя")]
    public void Mixed_adjective_and_passive_readings_share_only_proved_nominal_disagreement(
        string badText, string goodText, string subject, string marker, string target, string adjectiveLemma, string passiveLemma)
    {
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            TextAnalysis bad = session.AnalyzeText(badText, false, options, default);
            int start = badText.IndexOf(target, StringComparison.Ordinal);
            int token = SingleWordTokenAt(bad, start, target.Length);
            var occurrence = bad.ReadingInventory!.Occurrences.Single(o => o.TokenIndex == token);
            var rows = bad.ReadingInventory.Sets[occurrence.ReadingSetIndex].ResolvedReadings;
            Assert.HasCount(2, rows, badText);
            TextReadingSnapshot adjective = rows.Single(r => r.Features.PartOfSpeech == MorphologicalPartOfSpeech.Adjective);
            TextReadingSnapshot passive = rows.Single(r => r.Features.ParticipleKind == MorphologicalParticipleKind.PastPassive);
            Assert.AreEqual(adjectiveLemma, adjective.Raw.Lemma, badText);
            Assert.AreEqual(passiveLemma, passive.Raw.Lemma, badText);
            AssertSinglePredicativeWarning(bad, badText, start, target.Length, PredicativeNominalRule);
            AssertBridgedSubject(bad, subject, marker, options);
            var references = new[] { new TextReadingReference(token, 0), new TextReadingReference(token, 1) };
            TextDiagnostic warning = bad.Diagnostics.Single(d => d.Code == PredicativeMismatchCode);
            CollectionAssert.AreEqual(references, warning.Readings!.Where(r => r.TokenIndex == token).ToArray(), badText);
            TextSyntaxSupport complement = bad.Syntax!.Sentences.Single().Candidates.Single(c => c.Role == TextSyntaxRole.Complement &&
                c.Start == start && c.Length == target.Length).Targets.Single();
            CollectionAssert.AreEqual(references, complement.Readings.ToArray(), badText);
            TextAnalysis good = session.AnalyzeText(goodText, false, options, default);
            AssertNoActionableWarnings(good, goodText);
            AssertBridgedSubject(good, subject, marker, options);
            if (options.IncludeGrammarEvidence)
            {
                TextGrammarMatch match = bad.Grammar!.Matches.Single(m => m.RuleId == PredicativeNominalRule);
                Assert.AreEqual(TextGrammarAssessment.Mismatch, match.Assessment, badText);
                CollectionAssert.AreEqual(references, match.Conflicts.Single().Actual.ToArray(), badText);
                if (adjectiveLemma == "важен")
                    Assert.IsEmpty(match.Repairs, "важни is adjective-only and важени is passive-only in this package.");
                else
                    Assert.IsTrue(match.Repairs.Any(r => r.Edits.Count == 1 && r.Edits[0].TokenIndex == token &&
                        r.Edits[0].Replacement == good.Tokens[token].Text), badText);
                Assert.IsFalse(bad.Grammar.Matches.Any(m => m.RuleId is CopularAdjectiveRule or "grammar.agreement.passive_participle.v1"), badText);
            }
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    [DataRow("Те са подготвен.", "подготвени")]
    [DataRow("Те са отличен.", "отличени|отлични")]
    public void Established_plain_mixed_reading_repairs_remain_in_the_original_passive_lane(string text, string expected)
    {
        TextAnalysis analysis = session.AnalyzeText(text, false, new() { IncludeGrammarEvidence = true }, default);
        AssertInventoryAndSourceUnchanged(analysis, text);
        TextGrammarMatch match = analysis.Grammar!.Matches.Single(m => m.RuleId == "grammar.agreement.passive_participle.v1");
        Assert.AreEqual(TextGrammarAssessment.Mismatch, match.Assessment, text);
        CollectionAssert.AreEquivalent(expected.Split('|'), match.Repairs.Select(r => r.Edits.Single().Replacement).ToArray(), text);
        Assert.IsFalse(analysis.Grammar.Matches.Any(m => m.RuleId == PredicativeNominalRule), text);
        TextDiagnostic warning = analysis.Diagnostics.Single(d => d.Code == PredicativeMismatchCode);
        Assert.AreEqual("grammar.agreement.passive_participle.v1", warning.RuleId, text);
        Assert.AreEqual((6, text.Length - 7), (warning.Start, warning.Length), text);
    }

    [TestMethod, TestCategory("FullPackage")]
    public void Mixed_extended_predicative_does_not_offer_a_repair_that_discards_an_original_lexical_reading()
    {
        const string text = "Отличен са новите ми ученици.";
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            TextAnalysis analysis = session.AnalyzeText(text, false, options, default);
            AssertSinglePredicativeWarning(analysis, text, 0, 7, PredicativeNominalRule);
            AssertBridgedSubject(analysis, "новите ми ученици", "ми", options);
            TextDiagnostic warning = analysis.Diagnostics.Single(d => d.Code == PredicativeMismatchCode);
            CollectionAssert.AreEqual(new[] { new TextReadingReference(0, 0), new(0, 1), new(0, 2) },
                warning.Readings!.Where(r => r.TokenIndex == 0).ToArray());
            if (options.IncludeGrammarEvidence)
            {
                TextGrammarMatch match = analysis.Grammar!.Matches.Single(m => m.RuleId == PredicativeNominalRule);
                Assert.AreEqual(TextGrammarAssessment.Mismatch, match.Assessment);
                Assert.IsEmpty(match.Repairs, "отличени and отлични each lose at least one original paradigm interpretation.");
            }
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    [DataRow("Те биха били подготвен.", "подготвен")]
    [DataRow("Биха били важен личните ни документи.", "важен")]
    public void Lexical_bili_does_not_inherit_the_pure_copula_mixed_reading_verdict(string text, string target)
    {
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            TextAnalysis analysis = session.AnalyzeText(text, false, options, default);
            AssertInventoryAndSourceUnchanged(analysis, text);
            int start = text.IndexOf(target, StringComparison.Ordinal);
            Assert.IsFalse(analysis.Diagnostics.Any(d => d.Code == PredicativeMismatchCode && d.Start == start), text);
            if (options.IncludeGrammarEvidence)
                Assert.IsFalse(analysis.Grammar!.Matches.Any(m => m.RuleId == PredicativeNominalRule), text);
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    public void Comma_and_conjunction_connectors_keep_original_indices_and_exclude_possessive_markers()
    {
        const string text = "Нова, хубава и интересна книга.";
        TextAnalysis analysis = session.AnalyzeText(text, false, new() { IncludeNominalConstructions = true }, default);
        AssertInventoryAndSourceUnchanged(analysis, text);
        TextNominalPhrase phrase = analysis.NominalConstructions!.Phrases.Single(p => p.HeadTokenIndex == 5);
        CollectionAssert.AreEqual(new[] { 0, 2, 4 }, phrase.ModifierTokenIndices.ToArray());
        CollectionAssert.AreEqual(new[] { 1, 3 }, phrase.ConnectorTokenIndices.ToArray());
        CollectionAssert.AreEqual(new[] { ",", "и" }, phrase.ConnectorTokenIndices.Select(i => analysis.Tokens[i].Text).ToArray());
        Assert.IsNotNull(phrase.ConjunctionReadings);
        Assert.IsTrue(phrase.ConjunctionReadings.All(r => r.TokenIndex == 3 &&
            ResolveInventoryReading(analysis, r).Features.PartOfSpeech == MorphologicalPartOfSpeech.Conjunction));
    }

    private static void AssertBridgedSubject(TextAnalysis analysis, string subjectText, string markerText, TextContextOptions options)
    {
        string text = analysis.Text;
        AssertInventoryAndSourceUnchanged(analysis, text);
        int start = text.IndexOf(subjectText, StringComparison.Ordinal), end = start + subjectText.Length;
        int[] tokens = WordTokenIndicesInSpan(analysis, start, subjectText.Length);
        int head = tokens[^1];
        int marker = tokens.Single(t => analysis.Tokens[t].Text == markerText);
        int[] connectors = tokens.Where(t => analysis.Tokens[t].Text == "и").ToArray();
        int[] members = tokens.Where(t => t != marker && !connectors.Contains(t)).ToArray();
        TextSyntaxSentence syntax = analysis.Syntax!.Sentences.Single();
        TextSyntaxCandidate role = syntax.Candidates.Single(c => c.Role == TextSyntaxRole.Subject && c.Start == start && c.Length == subjectText.Length);
        CollectionAssert.AreEqual(members, role.Targets.Select(t => t.TokenIndex).ToArray(), text);
        foreach (TextSyntaxSupport target in role.Targets)
            AssertValidSupportReferences(analysis, target.TokenIndex, target.Readings, target.GraphReadings, text);
        TextReadingReference[] markerRefs = role.Context.Where(c => c.TokenIndex == marker).SelectMany(c => c.Readings).ToArray();
        AssertValidSupportReferences(analysis, marker, markerRefs, null, text);
        foreach (TextReadingReference reference in markerRefs)
            Assert.IsTrue(markerText == "и"
                ? ResolveInventoryReading(analysis, reference).Features.PartOfSpeech == MorphologicalPartOfSpeech.Conjunction
                : ResolveInventoryReading(analysis, reference).Features is { PartOfSpeech: MorphologicalPartOfSpeech.Pronoun, IsShortForm: true }, text);
        if (markerText != "и")
        {
            TextSyntaxCandidate possessive = syntax.Candidates.Single(c => c.Role == TextSyntaxRole.Possessive && c.Start == analysis.Tokens[marker].Start);
            Assert.IsTrue(possessive.Context.Any(s => s.TokenIndex == head), text);
            Assert.IsFalse(syntax.Candidates.Any(c => c.Role == TextSyntaxRole.Object && c.Targets.Any(t => t.TokenIndex == marker)), text);
        }
        if (!options.IncludeNominalConstructions) return;
        TextNominalPhrase phrase = analysis.NominalConstructions!.Phrases.Single(p => p.HeadTokenIndex == head);
        Assert.AreEqual((start, end - start), (phrase.Start, phrase.Length), text);
        CollectionAssert.AreEqual(members.Where(t => t != head).ToArray(), phrase.ModifierTokenIndices.ToArray(), text);
        CollectionAssert.AreEqual(connectors, phrase.ConnectorTokenIndices.ToArray(), text);
        Assert.AreEqual(NominalAgreementAssessment.Compatible, phrase.Assessment, text);
        foreach (NominalHeadSupport support in phrase.HeadSupports)
            Assert.IsFalse(support.Members.Any(m => m.TokenIndex == marker), text);
    }

    // RBE сляп §7 explicitly attests a personal substantive; глух §7 and ням §5
    // independently exercise the same lexical-object boundary, beyond the original tiny list.
    [TestMethod, TestCategory("FullPackage")]
    [DataRow("Те никога не биха били сляп.", 0, 2, 13, 18, 23, 4)]
    [DataRow("Биха били сляп те.", 15, 2, 0, 5, 10, 4)]
    [DataRow("Сляп биха били те.", 15, 2, 5, 10, 0, 4)]
    [DataRow("Те биха били сляпа.", 0, 2, 3, 8, 13, 5)]
    [DataRow("Биха били сляп новите деца.", 15, 11, 0, 5, 10, 4)]
    [DataRow("Те биха били глух.", 0, 2, 3, 8, 13, 4)]
    [DataRow("Те биха били ням.", 0, 2, 3, 8, 13, 3)]
    public void Lexical_personal_objects_keep_copular_roles_ambiguous_and_original_evidence(
        string text, int subjectStart, int subjectLength, int finiteStart, int tailStart, int adjectiveStart, int adjectiveLength)
    {
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            TextAnalysis analysis = session.AnalyzeText(text, false, options, default);
            AssertNoActionableWarnings(analysis, text);
            AssertInventoryAndSourceUnchanged(analysis, text);
            int adjective = SingleWordTokenAt(analysis, adjectiveStart, adjectiveLength);
            int finite = SingleWordTokenAt(analysis, finiteStart, 4);
            int tail = SingleWordTokenAt(analysis, tailStart, 4);
            int[] subject = WordTokenIndicesInSpan(analysis, subjectStart, subjectLength);
            Assert.IsNotEmpty(subject, text);
            foreach (int token in new[] { finite, tail })
            {
                TextReadingOccurrence occurrence = analysis.ReadingInventory!.Occurrences.Single(o => o.TokenIndex == token);
                var rows = analysis.ReadingInventory.Sets[occurrence.ReadingSetIndex].ResolvedReadings;
                Assert.IsTrue(rows.Any(r => r.Raw.Lemma == "бия"), text);
                Assert.IsTrue(rows.Any(r => r.Raw.Lemma is "съм" or "бъда"), text);
            }
            TextSyntaxSentence syntax = analysis.Syntax!.Sentences.Single();
            Assert.IsTrue(syntax.Candidates.Any(c => c.Role == TextSyntaxRole.Subject &&
                c.Start == subjectStart && c.Length == subjectLength), text);
            Assert.IsTrue(syntax.Candidates.Any(c => c.Role == TextSyntaxRole.Predicate &&
                c.Targets.Any(t => t.TokenIndex == finite && t.Readings.Any(r => ResolveInventoryReading(analysis, r).Raw.Lemma == "бия"))), text);
            Assert.IsFalse(syntax.Candidates.Any(c => c.Role is TextSyntaxRole.Object or TextSyntaxRole.Complement &&
                c.Targets.Any(t => t.TokenIndex == adjective)), "A viable lexical interpretation must not be projected as an established role.");
            if (!options.IncludeGrammarEvidence) continue;
            TextGrammarMatch match = analysis.Grammar!.Matches.Single(m => m.RuleId == CopularAdjectiveRule &&
                m.DependentTokenIndices.SequenceEqual(new[] { adjective }));
            Assert.AreEqual(TextGrammarAssessment.Ambiguous, match.Assessment, text);
            Assert.AreEqual("competing_predicative_role", match.Reason, text);
            CollectionAssert.AreEqual(subject, match.ControllerTokenIndices.ToArray(), text);
            Assert.IsEmpty(match.Repairs, text);
            AssertGrammarMatchSpanContainsParticipants(analysis, 0, match, text);
            foreach (TextReadingReference reference in match.Conflicts.SelectMany(c => c.Actual.Concat(c.ExpectedFrom)))
                _ = ResolveInventoryReading(analysis, reference);
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    public void Plural_substantive_with_real_finite_homographs_keeps_all_readings_and_unforced_roles()
    {
        const string text = "Те биха били слепи.";
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            TextAnalysis analysis = session.AnalyzeText(text, false, options, default);
            AssertNoActionableWarnings(analysis, text);
            AssertInventoryAndSourceUnchanged(analysis, text);
            int target = SingleWordTokenAt(analysis, 13, 5);
            TextReadingOccurrence occurrence = analysis.ReadingInventory!.Occurrences.Single(o => o.TokenIndex == target);
            var rows = analysis.ReadingInventory.Sets[occurrence.ReadingSetIndex].ResolvedReadings;
            Assert.HasCount(5, rows, text);
            Assert.HasCount(1, rows.Where(r => r.Raw.Lemma == "сляп" && r.Features is
                { PartOfSpeech: MorphologicalPartOfSpeech.Adjective, Number: MorphologicalNumber.Plural }), text);
            Assert.HasCount(4, rows.Where(r => r.Raw.Lemma == "слепя" && r.Features.PartOfSpeech == MorphologicalPartOfSpeech.Verb), text);
            Assert.HasCount(1, rows.Where(r => r.Raw.Lemma == "слепя" && r.Features.VerbForm == MorphologicalVerbForm.Imperative), text);
            Assert.HasCount(3, rows.Where(r => r.Raw.Lemma == "слепя" && r.Features.VerbForm == MorphologicalVerbForm.Finite), text);
            if (!options.IncludeGrammarEvidence) continue;
            TextGrammarMatch match = analysis.Grammar!.Matches.Single(m => m.RuleId == CopularAdjectiveRule &&
                m.DependentTokenIndices.SequenceEqual(new[] { target }));
            Assert.AreEqual(TextGrammarAssessment.Ambiguous, match.Assessment, text);
            Assert.AreEqual("competing_predicative_role", match.Reason, text);
            Assert.IsEmpty(match.Conflicts, text);
            Assert.IsEmpty(match.Repairs, text);
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    [DataRow("Биха били сляп новите деца.", 10, 4, 15, 11, 22, 4)]
    [DataRow("Биха били интересна новите книги.", 10, 9, 20, 12, 27, 5)]
    public void Independent_postposed_nominal_core_survives_a_competing_lexical_predicate_role(
        string text, int adjectiveStart, int adjectiveLength, int phraseStart, int phraseLength, int headStart, int headLength)
    {
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            TextAnalysis analysis = session.AnalyzeText(text, false, options, default);
            AssertNoActionableWarnings(analysis, text);
            AssertInventoryAndSourceUnchanged(analysis, text);
            int adjective = SingleWordTokenAt(analysis, adjectiveStart, adjectiveLength);
            int head = SingleWordTokenAt(analysis, headStart, headLength);
            if (options.IncludeGrammarEvidence)
            {
                TextGrammarMatch match = analysis.Grammar!.Matches.Single(m => m.RuleId == CopularAdjectiveRule &&
                    m.DependentTokenIndices.SequenceEqual(new[] { adjective }));
                Assert.AreEqual(TextGrammarAssessment.Ambiguous, match.Assessment, text);
                TextGrammarConflict conflict = match.Conflicts.Single();
                Assert.AreEqual(adjective, conflict.TokenIndex, text);
                AssertValidSupportReferences(analysis, adjective, conflict.Actual, null, text);
                AssertValidSupportReferences(analysis, head, conflict.ExpectedFrom, null, text);
                Assert.IsEmpty(match.Repairs, text);
            }
            if (!options.IncludeNominalConstructions) continue;
            TextNominalPhrase phrase = analysis.NominalConstructions!.Phrases.Single(p => p.HeadTokenIndex == head);
            Assert.AreEqual((phraseStart, phraseLength), (phrase.Start, phrase.Length), text);
            Assert.AreEqual(NominalAgreementAssessment.Compatible, phrase.Assessment, text);
            CollectionAssert.AreEqual(WordTokenIndicesInSpan(analysis, phraseStart, phraseLength).Where(t => t != head).ToArray(),
                phrase.ModifierTokenIndices.ToArray(), text);
            Assert.IsFalse(phrase.ModifierTokenIndices.Contains(adjective), text);
            Assert.IsNotEmpty(phrase.HeadSupports, text);
            foreach (NominalHeadSupport support in phrase.HeadSupports)
            {
                TextReadingReference headReference = support.Reading ?? throw new AssertFailedException(text);
                Assert.IsNull(support.GraphReading, text);
                AssertValidSupportReferences(analysis, head, [headReference], null, text);
                foreach (NominalMemberSupport member in support.Members)
                {
                    Assert.IsFalse(member.TokenIndex == adjective, text);
                    Assert.IsEmpty(member.GraphReadings, text);
                    AssertValidSupportReferences(analysis, member.TokenIndex, member.Readings, null, text);
                }
            }
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    [DataRow("Новият деца играят.", 0, 6, "closed_exact_agreement.v1", "0:0|1:0", 0, 11, 1)]
    [DataRow("Биха чели интересна новите книги.", 10, 9, "local_exact_attribute_agreement.v1", "2:0|4:0", 10, 22, 4)]
    public void Independent_attribute_errors_outside_the_copular_boundary_keep_original_groups_and_exact_supports(
        string text, int targetStart, int targetLength, string rule, string references, int phraseStart, int phraseLength, int head)
    {
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            TextAnalysis analysis = session.AnalyzeText(text, false, options, default);
            AssertInventoryAndSourceUnchanged(analysis, text);
            TextDiagnostic warning = analysis.Diagnostics.Single(d => IsActionablePackageWarning(d.Code));
            Assert.AreEqual("productive_attribute_agreement_mismatch", warning.Code, text);
            Assert.AreEqual(rule, warning.RuleId, text);
            Assert.AreEqual((targetStart, targetLength), (warning.Start, warning.Length), text);
            Assert.IsNotNull(warning.Readings, text);
            CollectionAssert.AreEqual(references.Split('|'), warning.Readings
                .Select(r => $"{r.TokenIndex}:{r.CompleteReadingIndex}").ToArray(), text);
            foreach (TextReadingReference reference in warning.Readings)
                _ = ResolveInventoryReading(analysis, reference);
            if (!options.IncludeNominalConstructions) continue;
            TextNominalPhrase phrase = analysis.NominalConstructions!.Phrases.Single(p => p.HeadTokenIndex == head);
            Assert.AreEqual((phraseStart, phraseLength), (phrase.Start, phrase.Length), text);
            Assert.AreEqual(NominalAgreementAssessment.Mismatch, phrase.Assessment, text);
            CollectionAssert.AreEqual(WordTokenIndicesInSpan(analysis, phraseStart, phraseLength).Where(t => t != head).ToArray(),
                phrase.ModifierTokenIndices.ToArray(), text);
            Assert.IsNotEmpty(phrase.HeadSupports, text);
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    public void Competing_lexical_objects_keep_distinct_original_utf16_occurrences()
    {
        const string text = "😀. Биха били сляп те.\r\nСляп биха били те.";
        TextAnalysis analysis = session.AnalyzeText(text, false, new() { IncludeGrammarEvidence = true }, default);
        AssertNoActionableWarnings(analysis, text);
        AssertInventoryAndSourceUnchanged(analysis, text);
        TextGrammarMatch[] matches = analysis.Grammar!.Matches.Where(m => m.RuleId == CopularAdjectiveRule).ToArray();
        Assert.HasCount(2, matches);
        CollectionAssert.AreEqual(new[] { (14, 4), (24, 4) }, matches.Select(m => analysis.Tokens[m.DependentTokenIndices.Single()])
            .Select(t => (t.Start, t.Length)).ToArray());
        foreach (TextGrammarMatch match in matches)
        {
            Assert.AreEqual(TextGrammarAssessment.Ambiguous, match.Assessment);
            Assert.AreEqual("competing_predicative_role", match.Reason);
            Assert.IsEmpty(match.Repairs);
            TextGrammarConflict conflict = match.Conflicts.Single();
            Assert.AreEqual(match.DependentTokenIndices.Single(), conflict.TokenIndex);
            foreach (TextReadingReference reference in conflict.Actual.Concat(conflict.ExpectedFrom))
            {
                _ = ResolveInventoryReading(analysis, reference);
                TokenAnalysis token = analysis.Tokens[reference.TokenIndex];
                Assert.AreEqual(token.Text, text.Substring(token.Start, token.Length));
                Assert.IsTrue(token.Start >= match.Start && token.Start + token.Length <= match.Start + match.Length);
            }
        }
        Assert.IsFalse(matches[0].Conflicts.SelectMany(c => c.Actual.Concat(c.ExpectedFrom)).Select(r => r.TokenIndex)
            .Intersect(matches[1].Conflicts.SelectMany(c => c.Actual.Concat(c.ExpectedFrom)).Select(r => r.TokenIndex)).Any());
    }

    [TestMethod, TestCategory("FullPackage")]
    [DataRow("Ние бихме били готови.", "Ние бихме били готов.", "Ние", "бихме", "били", "готови", "готов")]
    [DataRow("Бихме били готови ние.", "Бихме били готов ние.", "ние", "Бихме", "били", "готови", "готов")]
    [DataRow("Готови бихме били ние.", "Готов бихме били ние.", "ние", "бихме", "били", "Готови", "Готов")]
    [DataRow("Утре бихме били готови ние.", "Утре бихме били готов ние.", "ние", "бихме", "били", "готови", "готов")]
    [DataRow("Ние утре бихме били готови.", "Ние утре бихме били готов.", "Ние", "бихме", "били", "готови", "готов")]
    [DataRow("Биха били готови те.", "Биха били готов те.", "те", "Биха", "били", "готови", "готов")]
    [DataRow("Новите деца биха били готови.", "Новите деца биха били готов.", "Новите деца", "биха", "били", "готови", "готов")]
    [DataRow("Биха били готови новите деца.", "Биха били готов новите деца.", "новите деца", "Биха", "били", "готови", "готов")]
    [DataRow("Утре биха били готови новите деца.", "Утре биха били готов новите деца.", "новите деца", "биха", "били", "готови", "готов")]
    [DataRow("Готови биха били новите деца.", "Готов биха били новите деца.", "новите деца", "биха", "били", "Готови", "Готов")]
    [DataRow("Новият ученик би бил готов.", "Новият ученик би бил готова.", "Новият ученик", "би", "бил", "готов", "готова")]
    [DataRow("Би бил готов новият ученик.", "Би бил готова новият ученик.", "новият ученик", "Би", "бил", "готов", "готова")]
    [DataRow("Готов би бил новият ученик.", "Готова би бил новият ученик.", "новият ученик", "би", "бил", "Готов", "Готова")]
    public void Conditional_copular_word_order_pairs_keep_shared_subject_and_diagnose_predicative_adjective(
        string goodText, string badText, string subjectSpanText, string finiteText, string tailText,
        string goodAdjectiveText, string badAdjectiveText)
    {
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            TextAnalysis good = session.AnalyzeText(goodText, false, options, default);
            AssertNoActionableWarnings(good, goodText);
            AssertSharedCopularRelation(
                good,
                goodText,
                options,
                FindOccurrenceStart(goodText, subjectSpanText, 0),
                subjectSpanText.Length,
                FindOccurrenceStart(goodText, finiteText, 0),
                finiteText.Length,
                FindOccurrenceStart(goodText, goodAdjectiveText, 0),
                goodAdjectiveText.Length,
                TextGrammarAssessment.Compatible,
                FindOccurrenceStart(goodText, tailText, 0),
                tailText.Length);

            TextAnalysis bad = session.AnalyzeText(badText, false, options, default);
            int badAdjStart = FindOccurrenceStart(badText, badAdjectiveText, 0);
            AssertSinglePredicativeWarning(bad, badText, badAdjStart, badAdjectiveText.Length, ClauseFusionAgreementRule);
            AssertSharedCopularRelation(
                bad,
                badText,
                options,
                FindOccurrenceStart(badText, subjectSpanText, 0),
                subjectSpanText.Length,
                FindOccurrenceStart(badText, finiteText, 0),
                finiteText.Length,
                badAdjStart,
                badAdjectiveText.Length,
                TextGrammarAssessment.Mismatch,
                FindOccurrenceStart(badText, tailText, 0),
                tailText.Length);
        }
    }

    // These are precise successors of three old word-order pairs and the old conditional
    // невинна hard-warning row. Their original morphological disagreement is still checked;
    // no closed lexical evidence excludes an object of бия (готово even has RBE §6 noun use).
    [TestMethod, TestCategory("FullPackage")]
    [DataRow("Новите деца биха били готови.", "Новите деца биха били готово.", "готови", "готово", true,
        "Новите деца са готови.", "Новите деца са готово.")]
    [DataRow("Новите книги биха били интересни.", "Новите книги биха били интересна.", "интересни", "интересна", false,
        "Новите книги са интересни.", "Новите книги са интересна.")]
    [DataRow("Биха били интересни новите книги.", "Биха били интересна новите книги.", "интересни", "интересна", false,
        "Интересни са новите книги.", "Интересна са новите книги.")]
    [DataRow("Той не би бил невинен.", "Той не би бил невинна.", "невинен", "невинна", false,
        "Той не е невинен.", "Той не е невинна.")]
    public void Unresolved_lexical_objects_retain_conditional_disagreement_and_plain_copula_precision(
        string goodText, string badText, string goodAdjective, string badAdjective, bool goodReviewed,
        string plainGood, string plainBad)
    {
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            foreach ((string text, string adjective, bool disagrees, bool reviewed) in new[]
            {
                (goodText, goodAdjective, false, goodReviewed),
                (badText, badAdjective, true, false)
            })
            {
                TextAnalysis analysis = session.AnalyzeText(text, false, options, default);
                AssertNoActionableWarnings(analysis, text);
                AssertInventoryAndSourceUnchanged(analysis, text);
                int start = text.IndexOf(adjective, StringComparison.OrdinalIgnoreCase);
                int target = SingleWordTokenAt(analysis, start, adjective.Length);
                if (!reviewed)
                    Assert.IsFalse(analysis.Syntax!.Sentences.Single().Candidates.Any(c =>
                        c.Role is TextSyntaxRole.Object or TextSyntaxRole.Complement &&
                        c.Targets.Any(t => t.TokenIndex == target)), text);
                if (!options.IncludeGrammarEvidence) continue;
                TextGrammarMatch match = analysis.Grammar!.Matches.Single(m => m.RuleId == CopularAdjectiveRule &&
                    m.DependentTokenIndices.SequenceEqual(new[] { target }));
                Assert.AreEqual(reviewed ? TextGrammarAssessment.Compatible : TextGrammarAssessment.Ambiguous,
                    match.Assessment, text);
                string? expectedReason = reviewed ? null : adjective == "невинен"
                    ? "competing_predicative_role" : "unresolved_lexical_object_role";
                Assert.AreEqual(expectedReason, match.Reason, text);
                Assert.IsEmpty(match.Repairs, text);
                Assert.HasCount(disagrees ? 1 : 0, match.Conflicts, text);
                if (disagrees)
                {
                    TextGrammarConflict conflict = match.Conflicts.Single();
                    Assert.AreEqual(target, conflict.TokenIndex, text);
                    AssertValidSupportReferences(analysis, target, conflict.Actual, null, text);
                    Assert.IsTrue(conflict.Actual.All(r => ResolveInventoryReading(analysis, r).Features.PartOfSpeech ==
                        MorphologicalPartOfSpeech.Adjective), text);
                    foreach (TextReadingReference reference in conflict.ExpectedFrom)
                        _ = ResolveInventoryReading(analysis, reference);
                    Assert.IsNotEmpty(conflict.ExpectedFrom, text);
                }
            }
            TextAnalysis goodPlain = session.AnalyzeText(plainGood, false, options, default);
            AssertNoActionableWarnings(goodPlain, plainGood);
            TextAnalysis badPlain = session.AnalyzeText(plainBad, false, options, default);
            TextDiagnostic warning = badPlain.Diagnostics.Single(d => d.Code == PredicativeMismatchCode);
            Assert.AreEqual(plainBad.IndexOf(badAdjective, StringComparison.OrdinalIgnoreCase), warning.Start, plainBad);
            Assert.AreEqual(badAdjective.Length, warning.Length, plainBad);
            AssertInventoryAndSourceUnchanged(goodPlain, plainGood);
            AssertInventoryAndSourceUnchanged(badPlain, plainBad);
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    [DataRow("Новата книга е интересна.", "Новата книга е интересен.", "Новата книга", "е", "интересна", "интересен", CopularAdjectiveRule)]
    [DataRow("Интересна е новата книга.", "Интересен е новата книга.", "новата книга", "е", "Интересна", "Интересен", ClauseFusionAgreementRule)]
    [DataRow("Новите книги са интересни.", "Новите книги са интересна.", "Новите книги", "са", "интересни", "интересна", CopularAdjectiveRule)]
    [DataRow("Новите деца са готови.", "Новите деца са готово.", "Новите деца", "са", "готови", "готово", CopularAdjectiveRule)]
    [DataRow("Интересни са новите книги.", "Интересна са новите книги.", "новите книги", "са", "Интересни", "Интересна", ClauseFusionAgreementRule)]
    [DataRow("Новият разказ е интересен.", "Новият разказ е интересна.", "Новият разказ", "е", "интересен", "интересна", CopularAdjectiveRule)]
    [DataRow("Интересен е новият разказ.", "Интересна е новият разказ.", "новият разказ", "е", "Интересен", "Интересна", ClauseFusionAgreementRule)]
    [DataRow("Хубава е новата книга.", "Хубав е новата книга.", "новата книга", "е", "Хубава", "Хубав", ClauseFusionAgreementRule)]
    [DataRow("Интересна беше новата книга.", "Интересен беше новата книга.", "новата книга", "беше", "Интересна", "Интересен", ClauseFusionAgreementRule)]
    [DataRow("Хубави бяха новите книги.", "Хубава бяха новите книги.", "новите книги", "бяха", "Хубави", "Хубава", ClauseFusionAgreementRule)]
    [DataRow("Интересна е книгата.", "Интересен е книгата.", "книгата", "е", "Интересна", "Интересен", ClauseFusionAgreementRule)]
    public void Simple_copular_word_order_pairs_bind_definite_subject_without_complement_fallback(
        string goodText, string badText, string subjectSpanText, string finiteText,
        string goodAdjectiveText, string badAdjectiveText, string expectedDiagnosticRule)
    {
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            TextAnalysis good = session.AnalyzeText(goodText, false, options, default);
            AssertNoActionableWarnings(good, goodText);
            AssertSharedCopularRelation(
                good,
                goodText,
                options,
                FindOccurrenceStart(goodText, subjectSpanText, 0),
                subjectSpanText.Length,
                FindOccurrenceStart(goodText, finiteText, 0),
                finiteText.Length,
                FindOccurrenceStart(goodText, goodAdjectiveText, 0),
                goodAdjectiveText.Length,
                TextGrammarAssessment.Compatible,
                conditionalTailStart: null,
                conditionalTailLength: null);

            TextAnalysis bad = session.AnalyzeText(badText, false, options, default);
            int badAdjStart = FindOccurrenceStart(badText, badAdjectiveText, 0);
            AssertSinglePredicativeWarning(bad, badText, badAdjStart, badAdjectiveText.Length, expectedDiagnosticRule);
            AssertSharedCopularRelation(
                bad,
                badText,
                options,
                FindOccurrenceStart(badText, subjectSpanText, 0),
                subjectSpanText.Length,
                FindOccurrenceStart(badText, finiteText, 0),
                finiteText.Length,
                badAdjStart,
                badAdjectiveText.Length,
                TextGrammarAssessment.Mismatch,
                conditionalTailStart: null,
                conditionalTailLength: null);
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    [DataRow("Къща-музей отвори, а новата книга е интересен.", PredicativeMismatchCode, "интересен")]
    [DataRow("Къща-музей отвори, а новата книга е интересна.", PredicativeMismatchCode, null)]
    [DataRow("Вагон-ресторантът работи, а новата книга е интересен.", PredicativeMismatchCode, "интересен")]
    [DataRow("Вагон-ресторантът работи, а новата книга е интересна.", PredicativeMismatchCode, null)]
    [DataRow("Каравелови дойдоха, а новата книга е интересен.", PredicativeMismatchCode, "интересен")]
    [DataRow("Каравелови дойдоха, а новата книга е интересна.", PredicativeMismatchCode, null)]
    [DataRow("Къща-музей отвори, а новият книга пътува.", "productive_attribute_agreement_mismatch", "новият")]
    [DataRow("Къща-музей отвори, а новата книга пътува.", "productive_attribute_agreement_mismatch", null)]
    [DataRow("😀. Къща-музей отвори, а новата книга е интересен.", PredicativeMismatchCode, "интересен")]
    public void Lookup_bound_primary_clauses_revalidate_predicative_and_attribute_evidence_from_original_tokens(
        string text, string code, string? expectedTarget)
    {
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            TextAnalysis analysis = session.AnalyzeText(text, false, options, default);
            Assert.AreEqual(text, analysis.Text);
            Assert.IsTrue(analysis.Validation!.Available);
            TextDiagnostic[] warnings = analysis.Diagnostics.Where(d => d.Code == code).ToArray();
            Assert.HasCount(expectedTarget is null ? 0 : 1, warnings, text);
            if (expectedTarget is null) continue;
            TextDiagnostic warning = warnings.Single();
            Assert.AreEqual((text.LastIndexOf(expectedTarget, StringComparison.Ordinal), expectedTarget.Length),
                (warning.Start, warning.Length), text);
            Assert.AreEqual(expectedTarget, text.Substring(warning.Start, warning.Length));
            int target = analysis.Tokens.Select((token, index) => (token, index)).Single(item =>
                item.token.Start == warning.Start && item.token.Length == warning.Length).index;
            Assert.IsNull(warning.ProjectedText);
            Assert.IsNull(warning.GraphReadings);
            Assert.IsNotNull(warning.Readings);
            Assert.IsTrue(warning.Readings.Any(reference => reference.TokenIndex == target));
            Assert.IsTrue(warning.Readings.Any(reference => analysis.Tokens[reference.TokenIndex].Text == "книга"));
            foreach (TextReadingReference reference in warning.Readings) _ = ResolveInventoryReading(analysis, reference);
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    public void Supplementary_unicode_and_repeated_sentence_occurrences_preserve_exact_utf16_targets()
    {
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            const string u01 = "🙂. Интересен е новата книга.";
            TextAnalysis a01 = session.AnalyzeText(u01, false, options, default);
            AssertSinglePredicativeWarning(a01, u01, start: 4, length: 9, ClauseFusionAgreementRule);
            AssertSharedCopularRelation(a01, u01, options, subjectStart: 16, subjectLength: 12,
                finiteStart: 14, finiteLength: 1, predicativeStart: 4, predicativeLength: 9,
                TextGrammarAssessment.Mismatch, conditionalTailStart: null, conditionalTailLength: null);

            const string u02 = "🙂. Бихме били готов ние.";
            TextAnalysis a02 = session.AnalyzeText(u02, false, options, default);
            AssertSinglePredicativeWarning(a02, u02, start: 15, length: 5, ClauseFusionAgreementRule);
            AssertSharedCopularRelation(a02, u02, options, subjectStart: 21, subjectLength: 3,
                finiteStart: 4, finiteLength: 5, predicativeStart: 15, predicativeLength: 5,
                TextGrammarAssessment.Mismatch, conditionalTailStart: 10, conditionalTailLength: 4);

            const string u03 = "Интересна е новата книга. Интересен е новата книга.";
            TextAnalysis a03 = session.AnalyzeText(u03, false, options, default);
            AssertSinglePredicativeWarning(a03, u03, start: 26, length: 9, ClauseFusionAgreementRule);
            AssertSharedCopularRelation(a03, u03, options, subjectStart: 12, subjectLength: 12,
                finiteStart: 10, finiteLength: 1, predicativeStart: 0, predicativeLength: 9,
                TextGrammarAssessment.Compatible, conditionalTailStart: null, conditionalTailLength: null);
            AssertSharedCopularRelation(a03, u03, options, subjectStart: 38, subjectLength: 12,
                finiteStart: 36, finiteLength: 1, predicativeStart: 26, predicativeLength: 9,
                TextGrammarAssessment.Mismatch, conditionalTailStart: null, conditionalTailLength: null);

            const string u04 = "Бихме били готови ние. Бихме били готов ние.";
            TextAnalysis a04 = session.AnalyzeText(u04, false, options, default);
            AssertSinglePredicativeWarning(a04, u04, start: 34, length: 5, ClauseFusionAgreementRule);
            AssertSharedCopularRelation(a04, u04, options, subjectStart: 18, subjectLength: 3,
                finiteStart: 0, finiteLength: 5, predicativeStart: 11, predicativeLength: 6,
                TextGrammarAssessment.Compatible, conditionalTailStart: 6, conditionalTailLength: 4);
            AssertSharedCopularRelation(a04, u04, options, subjectStart: 40, subjectLength: 3,
                finiteStart: 23, finiteLength: 5, predicativeStart: 34, predicativeLength: 5,
                TextGrammarAssessment.Mismatch, conditionalTailStart: 29, conditionalTailLength: 4);
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    [DataRow("Те биха били добър отбор.", "", 0, 0)]
    [DataRow("Новите деца биха били добър отбор.", "", 0, 0)]
    [DataRow("Биха били добър отбор.", "отбор", 16, 5)]
    [DataRow("Добър отбор биха били те.", "", 0, 0)]
    [DataRow("Тя би била добър учител.", "", 0, 0)]
    [DataRow("Добър учител би била тя.", "", 0, 0)]
    [DataRow("Най-интересното е новата книга.", "", 0, 0)]
    [DataRow("Новата книга е подарък.", "", 0, 0)]
    [DataRow("Вие бихте били готова.", "", 0, 0)]
    [DataRow("Готова бихте били Вие.", "", 0, 0)]
    [DataRow("Щастлива сте Вие.", "", 0, 0)]
    [DataRow("Аз бих бил готов.", "", 0, 0)]
    [DataRow("Аз бих била готова.", "", 0, 0)]
    [DataRow("Те биха го били беззащитен.", "", 0, 0)]
    [DataRow("Новите деца биха го били беззащитен.", "", 0, 0)]
    [DataRow("Те биха се били за свободата си.", "", 0, 0)]
    [DataRow("Те биха били невинен.", "", 0, 0)]
    [DataRow("Той би детето.", "", 0, 0)]
    [DataRow("„Интересен е новата книга.“", "", 0, 0)]
    [DataRow("Знам, „бихме били готов ние“.", "", 0, 0)]
    [DataRow("Писмото би написал Иван.", "", 0, 0)]
    [DataRow("Интересен е. Новата книга пристигна.", "Новата книга", 13, 12)]
    [DataRow("С новата книга е интересно.", "новата книга", 2, 12)]
    [DataRow("Интересна е с новата книга.", "новата книга", 14, 12)]
    [DataRow("Интересен е ксбгх.", "ксбгх", 12, 5)]
    public void Nominal_equative_polite_lexical_and_boundary_controls_do_not_invent_copular_mismatches(
        string text, string forbiddenSubjectText, int forbiddenStart, int forbiddenLength)
    {
        foreach (bool includeUnknownProperNames in new[] { false, true })
        {
            foreach (TextContextOptions options in EvaluationOptionProfiles())
            {
                TextAnalysis analysis = session.AnalyzeText(text, includeUnknownProperNames, options, default);
                AssertInventoryAndSourceUnchanged(analysis, text);

                TextDiagnostic[] agreementWarnings = analysis.Diagnostics
                    .Where(d => IsActionablePackageWarning(d.Code) && d.Code != "unknown_word")
                    .ToArray();
                Assert.IsEmpty(agreementWarnings,
                    $"{text} (properNames={includeUnknownProperNames}): [{string.Join(',', agreementWarnings.Select(d => d.Code))}]");

                if (options.IncludeGrammarEvidence)
                {
                    Assert.IsFalse(analysis.Grammar!.Matches.Any(m =>
                        m.RuleId == CopularAdjectiveRule && m.Assessment == TextGrammarAssessment.Mismatch), text);
                }

                if (forbiddenLength > 0)
                {
                    Assert.AreEqual(forbiddenSubjectText, text.Substring(forbiddenStart, forbiddenLength), text);
                    int[] forbiddenTokens = WordTokenIndicesInSpan(analysis, forbiddenStart, forbiddenLength);
                    Assert.IsNotEmpty(forbiddenTokens, text);

                    TextSyntaxSentence copularSyntax = analysis.Syntax!.Sentences[0];
                    Assert.IsFalse(copularSyntax.Candidates.Any(c =>
                        c.Role == TextSyntaxRole.Subject &&
                        (c.Start == forbiddenStart && c.Length == forbiddenLength ||
                         c.Targets.Any(t => forbiddenTokens.Contains(t.TokenIndex)))),
                        $"{text}: forbidden span must not become Subject of sentence 0.");

                    TextContextSentence copularContext = analysis.Context!.Sentences[0];
                    Assert.IsFalse(copularContext.SelectedRoles.Any(r =>
                        r.Role == TextContextRole.Subject && forbiddenTokens.Contains(r.TokenIndex)),
                        $"{text}: forbidden token must not be selected Subject of sentence 0.");

                    if (options.IncludeGrammarEvidence)
                    {
                        Assert.IsFalse(analysis.Grammar!.Matches.Any(m =>
                            m.RuleId is CopularAdjectiveRule or CopularFiniteRule &&
                            m.ControllerTokenIndices.Any(forbiddenTokens.Contains)),
                            $"{text}: forbidden span must not control copular agreement.");
                    }
                }
            }
        }
    }

    [TestMethod, TestCategory("FullPackage")]
    public void Scoped_ambiguities_and_baseline_person_number_conflicts_remain_intact()
    {
        foreach (TextContextOptions options in EvaluationOptionProfiles())
        {
            TextAnalysis polite = session.AnalyzeText("Вие сте щастлива.", false, options, default);
            AssertNoActionableWarnings(polite, polite.Text);
            AssertInventoryAndSourceUnchanged(polite, polite.Text);
            TextSyntaxSentence politeSyntax = polite.Syntax!.Sentences.Single();
            Assert.HasCount(1, politeSyntax.Candidates.Where(c => c.Role == TextSyntaxRole.Subject && c.Start == 0 && c.Length == 3).ToArray());
            Assert.HasCount(1, politeSyntax.Candidates.Where(c => c.Role == TextSyntaxRole.Predicate && c.Start == 4 && c.Length == 3).ToArray());
            Assert.HasCount(1, politeSyntax.Candidates.Where(c => c.Role == TextSyntaxRole.Complement && c.Start == 8 && c.Length == 8).ToArray());
            if (options.IncludeGrammarEvidence)
            {
                TextGrammarMatch politeMatch = polite.Grammar!.Matches.Single(m => m.RuleId == CopularAdjectiveRule);
                Assert.AreEqual(TextGrammarAssessment.Ambiguous, politeMatch.Assessment);
                Assert.AreEqual("polite_singular_address_possible", politeMatch.Reason);
                Assert.IsEmpty(politeMatch.Conflicts);
                Assert.IsEmpty(politeMatch.Repairs);
            }

            TextAnalysis politeInvertedCond = session.AnalyzeText("Готова бихте били Вие.", false, options, default);
            AssertNoActionableWarnings(politeInvertedCond, politeInvertedCond.Text);
            AssertInventoryAndSourceUnchanged(politeInvertedCond, politeInvertedCond.Text);
            TextSyntaxSentence politeCondSyntax = politeInvertedCond.Syntax!.Sentences.Single();
            Assert.HasCount(1, politeCondSyntax.Candidates.Where(c => c.Role == TextSyntaxRole.Subject && c.Start == 18 && c.Length == 3).ToArray());
            Assert.HasCount(1, politeCondSyntax.Candidates.Where(c => c.Role == TextSyntaxRole.Predicate && c.Start == 7 && c.Length == 5).ToArray());
            Assert.HasCount(1, politeCondSyntax.Candidates.Where(c => c.Role == TextSyntaxRole.Complement && c.Start == 0 && c.Length == 6).ToArray());
            if (options.IncludeGrammarEvidence)
            {
                TextGrammarMatch politeCondMatch = politeInvertedCond.Grammar!.Matches.Single(m => m.RuleId == CopularAdjectiveRule);
                Assert.AreEqual(TextGrammarAssessment.Ambiguous, politeCondMatch.Assessment);
                Assert.AreEqual("polite_singular_address_possible", politeCondMatch.Reason);
            }

            TextAnalysis n15 = session.AnalyzeText("Те биха били невинен.", false, options, default);
            AssertNoActionableWarnings(n15, n15.Text);
            AssertInventoryAndSourceUnchanged(n15, n15.Text);
            TextSyntaxSentence n15Syntax = n15.Syntax!.Sentences.Single();
            TextSyntaxCandidate n15Subject = n15Syntax.Candidates.Single(c => c.Role == TextSyntaxRole.Subject);
            Assert.AreEqual((0, 2), (n15Subject.Start, n15Subject.Length));
            TextSyntaxCandidate n15Predicate = n15Syntax.Candidates.Single(c => c.Role == TextSyntaxRole.Predicate);
            Assert.AreEqual((3, 4), (n15Predicate.Start, n15Predicate.Length));
            TextSyntaxSupport n15CarrierTarget = n15Predicate.Targets.Single();
            Assert.IsTrue(n15CarrierTarget.Readings.Any(r => IsFiniteCopularReading(n15, r)),
                "N15 carrier must retain its finite съм/бъда reading.");
            Assert.IsTrue(n15CarrierTarget.Readings.Any(r => ResolveInventoryReading(n15, r).Raw.Lemma == "бия"),
                "N15 carrier must retain its competing lexical бия reading.");
            Assert.IsFalse(n15Syntax.Candidates.Any(c =>
                c.Role is TextSyntaxRole.Complement or TextSyntaxRole.Object && c.Start == 13 && c.Length == 7),
                "N15 must not force Complement or Object on competing substantive/predicative невинен.");

            TextAnalysis pluralSubstantive = session.AnalyzeText("Новите деца биха били невинен.", false, options, default);
            AssertNoActionableWarnings(pluralSubstantive, pluralSubstantive.Text);
            AssertInventoryAndSourceUnchanged(pluralSubstantive, pluralSubstantive.Text);
            if (options.IncludeGrammarEvidence)
            {
                TextGrammarMatch pluralSubMatch = pluralSubstantive.Grammar!.Matches.Single(m => m.RuleId == CopularAdjectiveRule);
                Assert.AreEqual(TextGrammarAssessment.Ambiguous, pluralSubMatch.Assessment, pluralSubstantive.Text);
                Assert.IsEmpty(pluralSubMatch.Repairs, pluralSubstantive.Text);
            }

            TextAnalysis competingPostposed = session.AnalyzeText("Биха били болни новите деца.", false, options, default);
            AssertNoActionableWarnings(competingPostposed, competingPostposed.Text);
            AssertInventoryAndSourceUnchanged(competingPostposed, competingPostposed.Text);
            if (options.IncludeGrammarEvidence)
            {
                TextGrammarMatch compMatch = competingPostposed.Grammar!.Matches.Single(m => m.RuleId == CopularAdjectiveRule);
                Assert.AreEqual(TextGrammarAssessment.Ambiguous, compMatch.Assessment, competingPostposed.Text);
                Assert.IsEmpty(compMatch.Repairs, competingPostposed.Text);
            }
            if (options.IncludeNominalConstructions)
            {
                int bolniTok = SingleWordTokenAt(competingPostposed, 10, 5);
                int noviteTok = SingleWordTokenAt(competingPostposed, 16, 6);
                int decaTok = SingleWordTokenAt(competingPostposed, 23, 4);
                TextNominalPhrase compPhrase = competingPostposed.NominalConstructions!.Phrases.Single(p => p.HeadTokenIndex == decaTok);
                CollectionAssert.AreEqual(new[] { bolniTok, noviteTok }, compPhrase.ModifierTokenIndices.ToArray(),
                    "Competing role hypothesis must not impose a hard NP boundary that erases a compatible modifier.");
            }

            TextAnalysis bilaHomograph = session.AnalyzeText("Той би била тук.", false, options, default);
            AssertNoActionableWarnings(bilaHomograph, bilaHomograph.Text);
            Assert.IsTrue(bilaHomograph.PredicateLinks!.Sentences.SelectMany(s => s.Links).Any(l => l.Kind == ConditionalLinkKind));
            TextReadingOccurrence bilaOcc = bilaHomograph.ReadingInventory!.Occurrences.Single(o => o.Text == "била");
            Assert.IsTrue(bilaHomograph.ReadingInventory.Sets[bilaOcc.ReadingSetIndex].ResolvedReadings.Any(r =>
                r.Raw.Lemma == "било" && r.Features is { PartOfSpeech: MorphologicalPartOfSpeech.Noun, Number: MorphologicalNumber.Plural }));
            AssertInventoryAndSourceUnchanged(bilaHomograph, bilaHomograph.Text);
            if (options.IncludeGrammarEvidence)
            {
                Assert.IsTrue(bilaHomograph.Grammar!.Matches.Any(m =>
                    m.RuleId == ActiveControllerRule && m.Assessment == TextGrammarAssessment.Ambiguous));
            }
        }

        foreach (string scopedAmbiguous in new[] { "Малката книга е много хубав.", "Малката стая е хубав." })
        {
            foreach (bool includeUnknownProperNames in new[] { false, true })
            {
                foreach (TextContextOptions options in EvaluationOptionProfiles())
                {
                    TextAnalysis evaluated = session.AnalyzeText(scopedAmbiguous, includeUnknownProperNames, options, default);
                    AssertNoActionableWarnings(evaluated, scopedAmbiguous);
                    AssertInventoryAndSourceUnchanged(evaluated, scopedAmbiguous);
                    if (scopedAmbiguous == "Малката стая е хубав.")
                    {
                        TextSyntaxSentence syntax = evaluated.Syntax!.Sentences.Single();
                        Assert.AreEqual("Abstained", syntax.Route, scopedAmbiguous);
                        Assert.IsEmpty(syntax.Candidates, scopedAmbiguous);
                    }
                    if (options.IncludeGrammarEvidence)
                    {
                        TextGrammarMatch adj = evaluated.Grammar!.Matches.Single(m => m.RuleId == CopularAdjectiveRule);
                        Assert.AreEqual(TextGrammarAssessment.Ambiguous, adj.Assessment, scopedAmbiguous);
                        Assert.IsEmpty(adj.Repairs, scopedAmbiguous);
                    }
                }
            }
        }

        foreach ((string text, string expectedRule, int targetStart, int targetLength) in new[]
        {
            ("Аз би бил тук.", AnalyticFiniteRule, 3, 2),
            ("Тя би бил тук.", ActiveControllerRule, 6, 3),
            ("Ние бихме бил тук.", AuxiliaryParticipleRule, 10, 3),
            ("Ние сме хубав.", CopularAdjectiveRule, 8, 5)
        })
        {
            foreach (TextContextOptions options in EvaluationOptionProfiles())
            {
                TextAnalysis baseline = session.AnalyzeText(text, false, options, default);
                AssertInventoryAndSourceUnchanged(baseline, text);
                TextDiagnostic[] baselineWarnings = baseline.Diagnostics
                    .Where(d => IsActionablePackageWarning(d.Code) &&
                                d.Start == targetStart &&
                                d.Length == targetLength &&
                                d.ProjectedText is null &&
                                d.GraphReadings is null &&
                                d.Readings is { Count: > 0 })
                    .ToArray();
                Assert.IsNotEmpty(baselineWarnings, text);
                foreach (TextReadingReference support in baselineWarnings[0].Readings!)
                    _ = ResolveInventoryReading(baseline, support);

                if (options.IncludeGrammarEvidence)
                {
                    int targetToken = SingleWordTokenAt(baseline, targetStart, targetLength);
                    TextGrammarMatch mismatch = baseline.Grammar!.Matches.Single(m =>
                        m.RuleId == expectedRule &&
                        m.Assessment == TextGrammarAssessment.Mismatch &&
                        m.DependentTokenIndices.Contains(targetToken));
                    TextGrammarConflict conflict = mismatch.Conflicts.Single(c => c.TokenIndex == targetToken);
                    AssertValidSupportReferences(baseline, targetToken, conflict.Actual, null, $"{text}:BaselineActual");
                    Assert.IsNotEmpty(conflict.ExpectedFrom, text);
                    foreach (TextReadingReference expectedRef in conflict.ExpectedFrom)
                        _ = ResolveInventoryReading(baseline, expectedRef);
                }
            }
        }
    }

    private static TextContextOptions[] EvaluationOptionProfiles() =>
    [
        default,
        new()
        {
            IncludeGrammarEvidence = true,
            IncludeNominalConstructions = true,
            IncludeAdditionalRoleHeuristics = true
        }
    ];

    private static void AssertNoActionableWarnings(TextAnalysis analysis, string context)
    {
        TextDiagnostic[] warnings = analysis.Diagnostics.Where(d => IsActionablePackageWarning(d.Code)).ToArray();
        Assert.IsEmpty(warnings, $"{context}: [{string.Join(',', warnings.Select(d => $"{d.Code}@{d.Start}+{d.Length}"))}]");
    }

    private static void AssertSinglePredicativeWarning(
        TextAnalysis analysis, string text, int start, int length, string expectedRuleId)
    {
        TextDiagnostic[] warnings = analysis.Diagnostics.Where(d => IsActionablePackageWarning(d.Code)).ToArray();
        Assert.HasCount(1, warnings, $"{text}: [{string.Join(',', warnings.Select(d => $"{d.Code}@{d.Start}+{d.Length}"))}]");
        TextDiagnostic warning = warnings[0];
        Assert.AreEqual(PredicativeMismatchCode, warning.Code, text);
        Assert.AreEqual(expectedRuleId, warning.RuleId, text);
        Assert.AreEqual((start, length), (warning.Start, warning.Length), text);
        Assert.IsNull(warning.ProjectedText, text);
        Assert.IsNull(warning.GraphReadings, text);
        Assert.IsNotNull(warning.Readings, text);
        Assert.IsNotEmpty(warning.Readings, text);

        Assert.IsNotNull(analysis.ReadingInventory, text);
        foreach (TextReadingReference support in warning.Readings)
        {
            TextReadingSnapshot row = ResolveInventoryReading(analysis, support);
            if (IsConditionalVerbForm(analysis.Tokens[support.TokenIndex].Analysis?.NormalizedWord))
            {
                Assert.IsTrue(row.Raw.Lemma is "съм" or "бъда",
                    $"{text}: conditional proof must reference съм/бъда, not lexical {row.Raw.Lemma}.");
            }
        }
    }

    private static void AssertSharedCopularRelation(
        TextAnalysis analysis,
        string text,
        TextContextOptions options,
        int subjectStart,
        int subjectLength,
        int finiteStart,
        int finiteLength,
        int predicativeStart,
        int predicativeLength,
        TextGrammarAssessment expectedAssessment,
        int? conditionalTailStart,
        int? conditionalTailLength)
    {
        AssertInventoryAndSourceUnchanged(analysis, text);

        int sentenceIndex = SentenceIndexAt(analysis, finiteStart, finiteLength);
        Assert.AreEqual(sentenceIndex, SentenceIndexAt(analysis, subjectStart, subjectLength), text);
        Assert.AreEqual(sentenceIndex, SentenceIndexAt(analysis, predicativeStart, predicativeLength), text);

        int[] subjectTokens = WordTokenIndicesInSpan(analysis, subjectStart, subjectLength);
        Assert.IsNotEmpty(subjectTokens, text);
        int subjectHeadToken = SubjectHeadTokenIndex(analysis, subjectTokens);
        int finiteToken = SingleWordTokenAt(analysis, finiteStart, finiteLength);
        int predicativeToken = SingleWordTokenAt(analysis, predicativeStart, predicativeLength);
        int? tailToken = conditionalTailStart is int ts && conditionalTailLength is int tl
            ? SingleWordTokenAt(analysis, ts, tl)
            : null;
        HashSet<int> requiredSemanticTokens = [.. subjectTokens, finiteToken, predicativeToken];
        if (tailToken is int requiredTail)
            requiredSemanticTokens.Add(requiredTail);

        TextSyntaxSentence syntaxSentence = analysis.Syntax!.Sentences[sentenceIndex];
        TextSyntaxCandidate[] subjectCandidates = syntaxSentence.Candidates
            .Where(c => c.Role == TextSyntaxRole.Subject && c.Start == subjectStart && c.Length == subjectLength)
            .ToArray();
        Assert.HasCount(1, subjectCandidates, $"{text}: expected single Syntax Subject at {subjectStart}+{subjectLength}.");
        TextSyntaxCandidate subjectSyntax = subjectCandidates[0];
        ValidateSyntaxCandidateSupports(analysis, subjectSyntax, sentenceIndex, requiredSemanticTokens, $"{text}:SyntaxSubject");
        foreach (TextSyntaxSupport memberTarget in subjectSyntax.Targets)
        {
            CollectionAssert.Contains(subjectTokens, memberTarget.TokenIndex,
                $"{text}: Syntax Subject target token {memberTarget.TokenIndex} must belong to subject NP [{string.Join(',', subjectTokens)}].");
        }
        TextSyntaxSupport subjectTarget = subjectSyntax.Targets.Single(t => t.TokenIndex == subjectHeadToken);

        TextSyntaxCandidate[] predicateCandidates = syntaxSentence.Candidates
            .Where(c => c.Role == TextSyntaxRole.Predicate && c.Targets.Any(t => t.TokenIndex == finiteToken))
            .ToArray();
        Assert.HasCount(1, predicateCandidates, $"{text}: expected single Syntax Predicate on carrier token {finiteToken}.");
        TextSyntaxCandidate predicateSyntax = predicateCandidates[0];
        ValidateSyntaxCandidateSupports(analysis, predicateSyntax, sentenceIndex, requiredSemanticTokens, $"{text}:SyntaxPredicate");
        TextSyntaxSupport predicateTarget = predicateSyntax.Targets.Single(t => t.TokenIndex == finiteToken);

        TextSyntaxCandidate[] complementCandidates = syntaxSentence.Candidates
            .Where(c => c.Role == TextSyntaxRole.Complement && c.Start == predicativeStart && c.Length == predicativeLength)
            .ToArray();
        Assert.HasCount(1, complementCandidates,
            $"{text}: expected single Syntax Complement on predicative adjective at {predicativeStart}+{predicativeLength}.");
        TextSyntaxCandidate complementSyntax = complementCandidates[0];
        ValidateSyntaxCandidateSupports(analysis, complementSyntax, sentenceIndex, requiredSemanticTokens, $"{text}:SyntaxComplement");
        TextSyntaxSupport complementTarget = complementSyntax.Targets.Single();
        Assert.AreEqual(predicativeToken, complementTarget.TokenIndex, text);
        foreach (TextReadingReference adjRef in complementTarget.Readings)
        {
            MorphologicalFeatures adjFeatures = ResolveInventoryReading(analysis, adjRef).Features;
            Assert.AreEqual(MorphologicalPartOfSpeech.Adjective, adjFeatures.PartOfSpeech, text);
            Assert.AreEqual(MorphologicalArticle.Indefinite, adjFeatures.Article, text);
        }
        TextSyntaxSupport[] complementCarrierSupports = complementSyntax.Context
            .Where(s => s.TokenIndex == finiteToken)
            .ToArray();
        Assert.HasCount(1, complementCarrierSupports, $"{text}: Syntax Complement context must reference carrier token {finiteToken}.");
        TextSyntaxSupport complementCarrierContext = complementCarrierSupports[0];
        Assert.IsTrue(complementCarrierContext.Readings.Any(r => IsFiniteCopularReading(analysis, r)),
            $"{text}: Syntax Complement carrier context must include a finite съм/бъда reading.");

        Assert.IsFalse(syntaxSentence.Candidates.Any(c =>
            c.Role == TextSyntaxRole.Complement &&
            (c.Start == subjectStart && c.Length == subjectLength ||
             c.Targets.Any(t => subjectTokens.Contains(t.TokenIndex)))),
            $"{text}: established Subject span must not be emitted as Complement.");

        TextContextSentence contextSentence = analysis.Context!.Sentences[sentenceIndex];
        TextContextRoleSelection contextSubject;
        TextContextRoleSelection contextCarrier;
        TextContextRoleSelection? contextPredicative = null;
        TextContextRoleSelection? contextConditionalTail = null;
        if (contextSentence.SelectedPredicateTokenIndex is int selectedPredicate)
        {
            Assert.AreEqual(finiteToken, selectedPredicate, $"{text}: SelectedPredicateTokenIndex must be carrier {finiteToken}.");
            Assert.AreEqual("Selected", syntaxSentence.Route, text);
            Assert.AreEqual(selectedPredicate, syntaxSentence.PredicateTokenIndex, text);
            contextSubject = contextSentence.SelectedRoles.Single(r => r.Role == TextContextRole.Subject);
            contextCarrier = contextSentence.SelectedRoles.Single(r => r.Role == TextContextRole.Predicate);
            Assert.AreEqual(subjectHeadToken, contextSubject.TokenIndex, text);
            Assert.AreEqual(finiteToken, contextCarrier.TokenIndex, text);
        }
        else
        {
            Assert.IsEmpty(contextSentence.SelectedRoles, text);
            TextContextCandidate[] coherentCandidates = contextSentence.Candidates
                .Where(c =>
                    c.PredicateTokenIndex == finiteToken &&
                    c.Roles.Any(r => r.Role == TextContextRole.Subject && r.TokenIndex == subjectHeadToken) &&
                    c.Roles.Any(r => r.Role == TextContextRole.Predicate && r.TokenIndex == finiteToken) ||
                    expectedAssessment == TextGrammarAssessment.Mismatch &&
                    c.AuthorityLane == ClauseFusionAgreementRule &&
                    c.PredicateTokenIndex == predicativeToken &&
                    c.Roles.Any(r => r.Role == TextContextRole.Subject && r.TokenIndex == subjectHeadToken) &&
                    c.Roles.Any(r => r.Role == TextContextRole.Predicate && r.TokenIndex == predicativeToken) &&
                    c.Roles.Any(r => r.Role == TextContextRole.NominalContext &&
                                     r.TokenIndex == finiteToken &&
                                     r.EvidenceCodes.Contains("clause_fusion_copular_carrier")) &&
                    (tailToken is not int reqTail || c.Roles.Any(r =>
                        r.Role == TextContextRole.NominalContext &&
                        r.TokenIndex == reqTail &&
                        r.EvidenceCodes.Contains("clause_fusion_copular_participle"))))
                .ToArray();
            Assert.IsNotEmpty(coherentCandidates,
                $"{text}: expected one coherent Context candidate binding subject {subjectHeadToken} and carrier {finiteToken}.");
            TextContextCandidate coherent = coherentCandidates[0];
            contextSubject = coherent.Roles.Single(r => r.Role == TextContextRole.Subject && r.TokenIndex == subjectHeadToken);
            contextCarrier = coherent.PredicateTokenIndex == finiteToken
                ? coherent.Roles.Single(r => r.Role == TextContextRole.Predicate && r.TokenIndex == finiteToken)
                : coherent.Roles.Single(r => r.Role == TextContextRole.NominalContext && r.TokenIndex == finiteToken);
            if (coherent.PredicateTokenIndex == predicativeToken)
            {
                contextPredicative = coherent.Roles.Single(r => r.Role == TextContextRole.Predicate && r.TokenIndex == predicativeToken);
                if (tailToken is int reqTail)
                    contextConditionalTail = coherent.Roles.Single(r => r.Role == TextContextRole.NominalContext && r.TokenIndex == reqTail);
            }
        }

        AssertValidSupportReferences(analysis, subjectHeadToken, contextSubject.Readings, contextSubject.GraphReadings, $"{text}:ContextSubject");
        AssertValidSupportReferences(analysis, finiteToken, contextCarrier.Readings, contextCarrier.GraphReadings, $"{text}:ContextCarrier");
        Assert.IsTrue(contextCarrier.Readings.All(r => IsFiniteCopularReading(analysis, r)),
            $"{text}: coherent Context carrier support must consist of finite съм/бъда readings.");
        if (contextPredicative is not null)
        {
            AssertValidSupportReferences(analysis, predicativeToken, contextPredicative.Readings, contextPredicative.GraphReadings, $"{text}:ContextPredicative");
            CollectionAssert.AreEqual(NormalizeReferences(contextPredicative.Readings), NormalizeReferences(complementTarget.Readings),
                $"{text}: Context and Syntax predicative adjective reading refs must match.");
        }
        if (contextConditionalTail is not null && tailToken is int ctxTail)
        {
            AssertValidSupportReferences(analysis, ctxTail, contextConditionalTail.Readings, contextConditionalTail.GraphReadings, $"{text}:ContextTail");
            Assert.IsTrue(contextConditionalTail.Readings.All(r => IsCopularParticipleReading(analysis, r)),
                $"{text}: coherent Context conditional tail must consist of съм/бъда participle readings.");
        }

        CollectionAssert.AreEqual(NormalizeReferences(contextSubject.Readings), NormalizeReferences(subjectTarget.Readings),
            $"{text}: coherent Context Subject and Syntax Subject target must share exact reading refs.");
        if (syntaxSentence.Route == "Selected")
        {
            CollectionAssert.AreEqual(NormalizeReferences(contextCarrier.Readings), NormalizeReferences(predicateTarget.Readings),
                $"{text}: Selected Context carrier and Syntax Predicate target must share exact reading refs.");
            CollectionAssert.AreEqual(NormalizeReferences(contextCarrier.Readings), NormalizeReferences(complementCarrierContext.Readings),
                $"{text}: Selected Context carrier and Syntax Complement context must share exact reading refs.");
        }
        else
        {
            AssertReferenceSubset(contextCarrier.Readings, predicateTarget.Readings,
                $"{text}: Context copular carrier refs must be retained in Syntax Predicate target.");
            AssertReferenceSubset(contextCarrier.Readings, complementCarrierContext.Readings,
                $"{text}: Context copular carrier refs must be retained in Syntax Complement carrier context.");
        }

        if (tailToken is int conditionalTail)
        {
            Assert.AreEqual(sentenceIndex, SentenceIndexAt(analysis, conditionalTailStart!.Value, conditionalTailLength!.Value), text);
            TextPredicateLink[] links = analysis.PredicateLinks!.Sentences[sentenceIndex].Links
                .Where(l => l.Kind == ConditionalLinkKind &&
                            l.Left.TokenIndex == finiteToken &&
                            l.Right.TokenIndex == conditionalTail)
                .ToArray();
            Assert.IsNotEmpty(links, $"{text}: expected {ConditionalLinkKind} link {finiteToken}->{conditionalTail}.");
            foreach (TextPredicateLink link in links)
            {
                AssertValidSupportReferences(analysis, finiteToken, link.Left.Readings, null, $"{text}:LinkLeft");
                AssertValidSupportReferences(analysis, conditionalTail, link.Right.Readings, null, $"{text}:LinkRight");
                foreach (TextReadingReference reference in link.Left.Readings)
                    Assert.IsTrue(IsFiniteCopularReading(analysis, reference), text);
                foreach (TextReadingReference reference in link.Right.Readings)
                {
                    MorphologicalFeatures features = ResolveInventoryReading(analysis, reference).Features;
                    Assert.AreEqual(MorphologicalVerbForm.Participle, features.VerbForm, text);
                    Assert.IsTrue(features.ParticipleKind is MorphologicalParticipleKind.PastAoristActive or
                        MorphologicalParticipleKind.PastImperfectActive, text);
                }
            }
            Assert.IsTrue(links.Any(l => l.Right.Readings.Any(r => IsCopularParticipleReading(analysis, r))),
                $"{text}: expected copular съм/бъда participle link.");
        }

        if (expectedAssessment == TextGrammarAssessment.Mismatch)
        {
            TextDiagnostic warning = analysis.Diagnostics.Single(d =>
                IsActionablePackageWarning(d.Code) && d.Start == predicativeStart && d.Length == predicativeLength);
            TextReadingReference[] warningSubjectRefs = warning.Readings!.Where(r => r.TokenIndex == subjectHeadToken).ToArray();
            TextReadingReference[] warningCarrierRefs = warning.Readings!.Where(r => r.TokenIndex == finiteToken).ToArray();
            TextReadingReference[] warningPredicativeRefs = warning.Readings!.Where(r => r.TokenIndex == predicativeToken).ToArray();
            AssertValidSupportReferences(analysis, subjectHeadToken, warningSubjectRefs, null, $"{text}:DiagnosticSubject");
            foreach (int subjTok in subjectTokens.Where(t => t != subjectHeadToken))
            {
                TextReadingReference[] warningModRefs = warning.Readings!.Where(r => r.TokenIndex == subjTok).ToArray();
                AssertValidSupportReferences(analysis, subjTok, warningModRefs, null, $"{text}:DiagnosticSubjectModifier[{subjTok}]");
            }
            AssertValidSupportReferences(analysis, finiteToken, warningCarrierRefs, null, $"{text}:DiagnosticCarrier");
            AssertValidSupportReferences(analysis, predicativeToken, warningPredicativeRefs, null, $"{text}:DiagnosticPredicative");
            CollectionAssert.AreEqual(NormalizeReferences(subjectTarget.Readings), NormalizeReferences(warningSubjectRefs),
                $"{text}: diagnostic subject refs must match shared Subject relation.");
            AssertReferenceSubset(warningCarrierRefs, contextCarrier.Readings,
                $"{text}: diagnostic carrier refs must come from coherent Context carrier.");
            Assert.IsTrue(warningCarrierRefs.All(r => IsFiniteCopularReading(analysis, r)), text);
            CollectionAssert.AreEqual(NormalizeReferences(complementTarget.Readings), NormalizeReferences(warningPredicativeRefs),
                $"{text}: diagnostic adjective refs must match Syntax Complement target.");
            if (tailToken is int expectedTail)
            {
                TextReadingReference[] warningTailRefs = warning.Readings!.Where(r => r.TokenIndex == expectedTail).ToArray();
                AssertValidSupportReferences(analysis, expectedTail, warningTailRefs, null, $"{text}:DiagnosticTail");
                Assert.IsTrue(warningTailRefs.All(r => IsCopularParticipleReading(analysis, r)), text);
                if (contextConditionalTail is not null)
                {
                    CollectionAssert.AreEqual(NormalizeReferences(contextConditionalTail.Readings), NormalizeReferences(warningTailRefs),
                        $"{text}: diagnostic tail refs must match Context conditional participle.");
                }
            }
        }

        if (options.IncludeNominalConstructions)
        {
            Assert.IsNotNull(analysis.NominalConstructions, text);
            Assert.IsTrue(analysis.NominalConstructions.Available, text);
            if (subjectTokens.Length > 1)
            {
                int[] expectedModifiers = subjectTokens.Where(t => t != subjectHeadToken).ToArray();
                TextNominalPhrase[] subjectPhrases = analysis.NominalConstructions.Phrases
                    .Where(p => p.HeadTokenIndex == subjectHeadToken)
                    .ToArray();
                Assert.HasCount(1, subjectPhrases, $"{text}: expected exact subject NP in NominalConstructions.");
                TextNominalPhrase subjectPhrase = subjectPhrases[0];
                Assert.AreEqual((subjectStart, subjectLength), (subjectPhrase.Start, subjectPhrase.Length), text);
                CollectionAssert.AreEqual(expectedModifiers, subjectPhrase.ModifierTokenIndices.ToArray(),
                    $"{text}: subject NP ModifierTokenIndices must retain internal modifiers without absorbing predicative adjective.");
                Assert.IsFalse(subjectPhrase.ModifierTokenIndices.Contains(predicativeToken),
                    $"{text}: owned predicative adjective must not appear in subject NP ModifierTokenIndices.");
                Assert.IsFalse(subjectPhrase.HeadSupports.SelectMany(h => h.Members).Any(m => m.TokenIndex == predicativeToken),
                    $"{text}: owned predicative adjective must not appear in subject NP HeadSupports.Members.");
            }
        }

        if (!options.IncludeGrammarEvidence)
            return;

        TextGrammarMatch[] adjectiveMatches = analysis.Grammar!.Matches
            .Where(m => m.RuleId == CopularAdjectiveRule &&
                        m.DependentTokenIndices.SequenceEqual(new[] { predicativeToken }))
            .ToArray();
        Assert.HasCount(1, adjectiveMatches, $"{text}: expected single {CopularAdjectiveRule} match on token {predicativeToken}.");
        TextGrammarMatch adjectiveMatch = adjectiveMatches[0];
        Assert.AreEqual(expectedAssessment, adjectiveMatch.Assessment, text);
        CollectionAssert.AreEqual(subjectTokens, adjectiveMatch.ControllerTokenIndices.ToArray(), text);
        AssertGrammarMatchSpanContainsParticipants(analysis, sentenceIndex, adjectiveMatch, $"{text}:{CopularAdjectiveRule}");
        int expectedHullStart = Math.Min(subjectStart, Math.Min(finiteStart,
            Math.Min(predicativeStart, conditionalTailStart ?? finiteStart)));
        int expectedHullEnd = Math.Max(subjectStart + subjectLength, Math.Max(finiteStart + finiteLength,
            Math.Max(predicativeStart + predicativeLength,
                conditionalTailStart is int cts && conditionalTailLength is int ctl ? cts + ctl : 0)));
        Assert.AreEqual((expectedHullStart, expectedHullEnd - expectedHullStart),
            (adjectiveMatch.Start, adjectiveMatch.Length),
            $"{text}: {CopularAdjectiveRule} match span must cover full original controller/group/dependent hull.");
        if (text == "Готови бихме били ние.")
            Assert.AreEqual((0, 21), (adjectiveMatch.Start, adjectiveMatch.Length), text);
        else if (text == "Интересна е новата книга.")
            Assert.AreEqual((0, 24), (adjectiveMatch.Start, adjectiveMatch.Length), text);
        if (expectedAssessment == TextGrammarAssessment.Compatible)
        {
            Assert.IsEmpty(adjectiveMatch.Conflicts, text);
            Assert.IsEmpty(adjectiveMatch.Repairs, text);
        }
        else
        {
            TextGrammarConflict conflict = adjectiveMatch.Conflicts.Single(c => c.TokenIndex == predicativeToken);
            AssertValidSupportReferences(analysis, predicativeToken, conflict.Actual, null, $"{text}:GrammarConflictActual");
            AssertValidSupportReferences(analysis, subjectHeadToken, conflict.ExpectedFrom, null, $"{text}:GrammarConflictExpectedFrom");
            CollectionAssert.AreEqual(NormalizeReferences(complementTarget.Readings), NormalizeReferences(conflict.Actual),
                $"{text}: Grammar conflict Actual refs must match Syntax Complement target.");
            CollectionAssert.AreEqual(NormalizeReferences(subjectTarget.Readings), NormalizeReferences(conflict.ExpectedFrom),
                $"{text}: Grammar conflict ExpectedFrom refs must match shared Subject head refs.");
        }

        string expectedFiniteRule = tailToken is not null ? AnalyticFiniteRule : CopularFiniteRule;
        TextGrammarMatch[] finiteMatches = analysis.Grammar.Matches
            .Where(m => m.RuleId == expectedFiniteRule &&
                        m.Assessment == TextGrammarAssessment.Compatible &&
                        m.ControllerTokenIndices.SequenceEqual(subjectTokens) &&
                        m.DependentTokenIndices.SequenceEqual(new[] { finiteToken }))
            .ToArray();
        Assert.HasCount(1, finiteMatches, $"{text}: expected Compatible {expectedFiniteRule} match.");
        AssertGrammarMatchSpanContainsParticipants(analysis, sentenceIndex, finiteMatches[0], $"{text}:{expectedFiniteRule}");

        if (tailToken is int tail)
        {
            TextGrammarMatch[] auxMatches = analysis.Grammar.Matches
                .Where(m => m.RuleId == AuxiliaryParticipleRule &&
                            m.Assessment == TextGrammarAssessment.Compatible &&
                            m.ControllerTokenIndices.SequenceEqual(new[] { finiteToken }) &&
                            m.DependentTokenIndices.SequenceEqual(new[] { tail }))
                .ToArray();
            Assert.HasCount(1, auxMatches, $"{text}: expected Compatible {AuxiliaryParticipleRule} match.");
            AssertGrammarMatchSpanContainsParticipants(analysis, sentenceIndex, auxMatches[0], $"{text}:{AuxiliaryParticipleRule}");
        }
    }

    private static void AssertInventoryAndSourceUnchanged(TextAnalysis analysis, string text)
    {
        Assert.AreEqual(text, analysis.Text, "Analysis must never rewrite source text.");
        Assert.IsNotNull(analysis.ReadingInventory, text);
        foreach (TextReadingOccurrence occurrence in analysis.ReadingInventory.Occurrences)
        {
            TextReadingSet set = analysis.ReadingInventory.Sets[occurrence.ReadingSetIndex];
            CollectionAssert.AreEqual(
                session.Lookup(occurrence.Text, LookupMode.Exact, 256).ToArray(),
                set.ResolvedReadings.Select(r => r.Raw).ToArray(),
                occurrence.Text);
            CollectionAssert.AreEqual(
                set.ResolvedReadings.Take(set.DisplayedReadingCount).Select(r => r.Raw).ToArray(),
                analysis.Tokens[occurrence.TokenIndex].Analysis!.Readings.ToArray(),
                occurrence.Text);
            Assert.AreEqual(occurrence.Text, analysis.Text.Substring(occurrence.Start, occurrence.Length), text);
        }
        foreach (TokenAnalysis token in analysis.Tokens.Where(t => IsConditionalVerbForm(t.Analysis?.NormalizedWord)))
        {
            Assert.IsTrue(token.Analysis!.Readings.Any(r => r.Lemma == "бия"),
                $"{text}: competing lexical бия reading must remain in token inventory.");
        }
    }

    private static bool IsConditionalVerbForm(string? normalizedWord) =>
        normalizedWord is "бих" or "би" or "бихме" or "бихте" or "биха" or "бил" or "била" or "било" or "били";

    private static bool IsActionablePackageWarning(string code) => code is not
        ("full_short_article_check_not_ready" or
         "article_prepositional_group_locally_assessed" or
         "hyphenated_degree_morphology_evidence" or
         "reviewed_word_formation_evidence" or
         "style_repetition_evidence" or
         "contextual_morphology_reading_evidence" or
         "proper_name_exact_morphology_given_name_evidence" or
         "proper_name_exact_morphology_family_name_evidence" or
         "proper_name_person_candidate");

    private static void ValidateSyntaxCandidateSupports(
        TextAnalysis analysis,
        TextSyntaxCandidate candidate,
        int sentenceIndex,
        HashSet<int> requiredSemanticTokens,
        string label)
    {
        Assert.IsNotEmpty(candidate.Targets, label);
        foreach (TextSyntaxSupport target in candidate.Targets)
            AssertValidSupportReferences(analysis, target.TokenIndex, target.Readings, target.GraphReadings, $"{label}:Target[{target.TokenIndex}]");

        SentenceSpan sentence = analysis.Sentences[sentenceIndex];
        foreach (TextSyntaxSupport ctx in candidate.Context)
        {
            Assert.IsNull(ctx.GraphReadings, $"{label}:Context[{ctx.TokenIndex}]: original exact supports must not carry GraphReadings.");
            Assert.IsTrue((uint)ctx.TokenIndex < (uint)analysis.Tokens.Count,
                $"{label}:Context[{ctx.TokenIndex}]: context token index out of range.");
            TokenAnalysis tok = analysis.Tokens[ctx.TokenIndex];
            Assert.AreEqual(TokenKind.Word, tok.Kind, $"{label}:Context[{ctx.TokenIndex}]: context support must reference a Word token.");
            Assert.IsTrue(tok.Start >= sentence.Start && tok.Start + tok.Length <= sentence.Start + sentence.Length,
                $"{label}:Context[{ctx.TokenIndex}]: context token must fall inside sentence {sentenceIndex}.");
            _ = analysis.ReadingInventory!.Occurrences.Single(o =>
                o.TokenIndex == ctx.TokenIndex && o.Start == tok.Start && o.Length == tok.Length);

            if (ctx.Readings.Count == 0)
            {
                Assert.AreEqual("SurfaceRule", ctx.Basis,
                    $"{label}:Context[{ctx.TokenIndex}]: empty readings are permitted only on SurfaceRule boundary bridges.");
                Assert.IsFalse(requiredSemanticTokens.Contains(ctx.TokenIndex),
                    $"{label}:Context[{ctx.TokenIndex}]: required semantic participant cannot use empty SurfaceRule support.");
            }
            else
            {
                AssertValidSupportReferences(analysis, ctx.TokenIndex, ctx.Readings, ctx.GraphReadings, $"{label}:Context[{ctx.TokenIndex}]");
            }
        }
    }

    private static void AssertGrammarMatchSpanContainsParticipants(
        TextAnalysis analysis,
        int sentenceIndex,
        TextGrammarMatch match,
        string label)
    {
        SentenceSpan sentence = analysis.Sentences[sentenceIndex];
        Assert.IsTrue(match.Length > 0 &&
                      match.Start >= sentence.Start &&
                      match.Start + match.Length <= sentence.Start + sentence.Length,
            $"{label}: match span {match.Start}+{match.Length} must be a non-empty substring within sentence {sentenceIndex} ({sentence.Start}+{sentence.Length}).");
        _ = analysis.Text.Substring(match.Start, match.Length);

        foreach (int tokenIndex in match.ControllerTokenIndices.Concat(match.DependentTokenIndices))
        {
            Assert.IsTrue((uint)tokenIndex < (uint)analysis.Tokens.Count, $"{label}: participant token {tokenIndex} out of range.");
            TokenAnalysis tok = analysis.Tokens[tokenIndex];
            Assert.IsTrue(tok.Start >= match.Start && tok.Start + tok.Length <= match.Start + match.Length,
                $"{label}: participant token '{tok.Text}' ({tok.Start}+{tok.Length}) must lie wholly inside match span {match.Start}+{match.Length}.");
        }
    }

    private static void AssertValidSupportReferences(
        TextAnalysis analysis,
        int expectedOwnerToken,
        IReadOnlyList<TextReadingReference> readings,
        IReadOnlyList<TextGraphReadingReference>? graphReadings,
        string label)
    {
        Assert.IsNull(graphReadings, $"{label}: original exact supports must not carry GraphReadings.");
        Assert.IsNotEmpty(readings, $"{label}: expected non-empty original reading references.");
        foreach (TextReadingReference reference in readings)
        {
            Assert.AreEqual(expectedOwnerToken, reference.TokenIndex,
                $"{label}: reference TokenIndex {reference.TokenIndex} does not match support token {expectedOwnerToken}.");
            _ = ResolveInventoryReading(analysis, reference);
        }
    }

    private static TextReadingReference[] NormalizeReferences(IEnumerable<TextReadingReference> references) =>
        references
            .Distinct()
            .OrderBy(r => r.TokenIndex)
            .ThenBy(r => r.CompleteReadingIndex)
            .ToArray();

    private static void AssertReferenceSubset(
        IReadOnlyList<TextReadingReference> subset,
        IReadOnlyList<TextReadingReference> superset,
        string message)
    {
        Assert.IsNotEmpty(subset, message);
        HashSet<TextReadingReference> allowed = superset.ToHashSet();
        foreach (TextReadingReference item in subset)
            Assert.IsTrue(allowed.Contains(item), $"{message} Missing ({item.TokenIndex}, {item.CompleteReadingIndex}).");
    }

    private static bool IsFiniteCopularReading(TextAnalysis analysis, TextReadingReference reference)
    {
        TextReadingSnapshot row = ResolveInventoryReading(analysis, reference);
        return row.Raw.Lemma is "съм" or "бъда" && row.Features.VerbForm == MorphologicalVerbForm.Finite;
    }

    private static bool IsCopularParticipleReading(TextAnalysis analysis, TextReadingReference reference)
    {
        TextReadingSnapshot row = ResolveInventoryReading(analysis, reference);
        return row.Raw.Lemma is "съм" or "бъда" &&
               row.Features.VerbForm == MorphologicalVerbForm.Participle &&
               row.Features.ParticipleKind is MorphologicalParticipleKind.PastAoristActive or MorphologicalParticipleKind.PastImperfectActive;
    }

    private static TextReadingSnapshot ResolveInventoryReading(TextAnalysis analysis, TextReadingReference reference)
    {
        TextReadingOccurrence occurrence = analysis.ReadingInventory!.Occurrences.Single(o => o.TokenIndex == reference.TokenIndex);
        IReadOnlyList<TextReadingSnapshot> rows = analysis.ReadingInventory.Sets[occurrence.ReadingSetIndex].ResolvedReadings;
        Assert.IsTrue((uint)reference.CompleteReadingIndex < (uint)rows.Count,
            $"{analysis.Text}: reading ordinal {reference.CompleteReadingIndex} out of range for token {reference.TokenIndex}.");
        return rows[reference.CompleteReadingIndex];
    }

    private static int FindOccurrenceStart(string text, string target, int occurrence)
    {
        int searchFrom = 0;
        int matched = 0;
        while (searchFrom <= text.Length - target.Length)
        {
            int found = text.IndexOf(target, searchFrom, StringComparison.Ordinal);
            Assert.IsTrue(found >= 0, $"Missing bounded occurrence {occurrence} of '{target}' in '{text}'.");
            int end = found + target.Length;
            bool leftBoundary = found == 0 || !char.IsLetterOrDigit(text[found - 1]);
            bool rightBoundary = end == text.Length || !char.IsLetterOrDigit(text[end]);
            if (leftBoundary && rightBoundary)
            {
                if (matched == occurrence)
                    return found;
                matched++;
            }
            searchFrom = found + 1;
        }
        Assert.Fail($"Missing bounded occurrence {occurrence} of '{target}' in '{text}'.");
        return -1;
    }

    private static int SentenceIndexAt(TextAnalysis analysis, int start, int length)
    {
        for (int i = 0; i < analysis.Sentences.Count; i++)
        {
            SentenceSpan s = analysis.Sentences[i];
            if (s.Start <= start && start + length <= s.Start + s.Length)
                return i;
        }
        Assert.Fail($"Span {start}+{length} does not fall within a single sentence of '{analysis.Text}'.");
        return -1;
    }

    private static int[] WordTokenIndicesInSpan(TextAnalysis analysis, int start, int length) =>
        analysis.Tokens
            .Select((token, index) => (token, index))
            .Where(pair => pair.token.Kind == TokenKind.Word &&
                           pair.token.Start >= start &&
                           pair.token.Start + pair.token.Length <= start + length)
            .Select(pair => pair.index)
            .ToArray();

    private static int SingleWordTokenAt(TextAnalysis analysis, int start, int length)
    {
        int[] matches = analysis.Tokens
            .Select((token, index) => (token, index))
            .Where(pair => pair.token.Kind == TokenKind.Word && pair.token.Start == start && pair.token.Length == length)
            .Select(pair => pair.index)
            .ToArray();
        Assert.HasCount(1, matches, $"Expected single Word token at {start}+{length} in '{analysis.Text}'.");
        return matches[0];
    }

    private static int SubjectHeadTokenIndex(TextAnalysis analysis, int[] subjectTokens)
    {
        if (subjectTokens.Length == 1)
            return subjectTokens[0];
        int[] nounTokens = subjectTokens
            .Where(index =>
            {
                TextReadingOccurrence occ = analysis.ReadingInventory!.Occurrences.Single(o => o.TokenIndex == index);
                return analysis.ReadingInventory.Sets[occ.ReadingSetIndex].ResolvedReadings
                    .Any(r => r.Features.PartOfSpeech == MorphologicalPartOfSpeech.Noun);
            })
            .ToArray();
        Assert.HasCount(1, nounTokens, $"Expected unique nominal head inside subject tokens [{string.Join(',', subjectTokens)}] of '{analysis.Text}'.");
        return nounTokens[0];
    }
}
