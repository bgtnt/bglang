using System.Net;
using System.Text;
using System.Text.Json;
using BgLang.Contracts;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static BgLang.Web.Tests.TextCompositionHttpFixture;

namespace BgLang.Web.Tests;

[TestClass, DoNotParallelize]
public sealed class AgreementHttpTests
{
    private const string Rule = "closed_exact_agreement.v1";
    private const string FiniteCode = "productive_morphology_agreement_mismatch";
    private const string SharedSubjectRule = "clause_fusion_shared_subject.v1";
    private const string SharedSubjectCondition = "shared_subject_coordination_conditional";
    private sealed record Example(string Text, string Code, int Target, int Start, int Length,
        string References, string ContextStatus, int SelectedRoles, string SyntaxRoute);

    [TestMethod, TestCategory("FullPackage"), DataRow("1"), DataRow("2")]
    public async Task Mixed_predicative_agreement_retains_both_original_roles_and_neutral_rule_on_the_shared_wire(string version)
    {
        await ContextCompositionHttpTests.WithPackage(async (_, session, client) =>
        {
            const string neutral = "grammar.agreement.predicative_nominal.v1";
            TextContextOptions options = new() { IncludeGrammarEvidence = true, IncludeNominalConstructions = true,
                IncludeAdditionalRoleHeuristics = true };
            (string Text, string Target, bool Mismatch, string CommonReplacement)[] cases =
            [
                ("Важен са личните ни документи.", "Важен", true, ""),
                ("Важен са националните и местните референдуми.", "Важен", true, ""),
                ("Подготвен са новите ми ученици.", "Подготвен", true, "Подготвени"),
                ("Важни са личните ни документи.", "Важни", false, ""),
                ("Подготвени са новите ми ученици.", "Подготвени", false, ""),
                ("Те биха били подготвен.", "подготвен", false, "")
            ];
            foreach ((string text, string target, bool mismatch, string commonReplacement) in cases)
            {
                TextAnalysis direct = session.AnalyzeText(text, false, options, default);
                TextDiagnostic[] warnings = direct.Diagnostics.Where(d => d.Code == "productive_predicative_agreement_mismatch").ToArray();
                Assert.HasCount(mismatch ? 1 : 0, warnings, text);
                if (mismatch)
                {
                    int token = direct.Tokens.Select((t, i) => (t, i)).Single(x => x.t.Text == target).i;
                    TextReadingReference[] references = [new(token, 0), new(token, 1)];
                    Assert.AreEqual(neutral, warnings[0].RuleId, text);
                    Assert.AreEqual((text.IndexOf(target, StringComparison.Ordinal), target.Length), (warnings[0].Start, warnings[0].Length), text);
                    CollectionAssert.AreEqual(references, warnings[0].Readings!.Where(r => r.TokenIndex == token).ToArray(), text);
                    TextGrammarMatch match = direct.Grammar!.Matches.Single(m => m.RuleId == neutral);
                    Assert.AreEqual(TextGrammarAssessment.Mismatch, match.Assessment, text);
                    CollectionAssert.AreEqual(references, match.Conflicts.Single().Actual.ToArray(), text);
                    if (commonReplacement.Length == 0) Assert.IsEmpty(match.Repairs, text);
                    else Assert.IsTrue(match.Repairs.Any(r => r.Edits.Count == 1 && r.Edits[0].TokenIndex == token &&
                        r.Edits[0].Replacement == commonReplacement), text);
                    SyntaxTreeResult tree = SyntaxTreeProjection.Build(direct);
                    Assert.IsTrue(tree.Edges.Any(e => e.Source == "grammar" && e.RuleId == neutral && e.To == token), text);
                    Assert.IsFalse(tree.Edges.Any(e => e.RuleId == neutral && e.Qualification is not null), text);
                }
                JsonElement raw = default;
                foreach (string format in new[] { HttpContract.RawFormat, SharedDonorResponse.AnalysisFormat })
                {
                    using JsonDocument encoded = await PostSharedSubject(client, version, text, format, options);
                    using JsonDocument restored = Restore(encoded);
                    JsonElement envelope = restored.RootElement;
                    Assert.AreEqual(version, envelope.GetProperty("apiVersion").GetString());
                    if (format == HttpContract.RawFormat) raw = envelope.Clone();
                    else Assert.IsTrue(SharedDonorResponseTests.SameJson(raw, envelope), text);
                    Assert.IsTrue(SharedDonorResponseTests.SameJson(JsonSerializer.SerializeToElement(direct, HttpContract.Json),
                        envelope.GetProperty("data")), text);
                }
            }
        });
    }

    [TestMethod, TestCategory("FullPackage"), DataRow("1"), DataRow("2")]
    public async Task Bridged_nominal_subjects_round_trip_original_roles_and_independent_agreement_mutations(string version)
    {
        await ContextCompositionHttpTests.WithPackage(async (_, session, client) =>
        {
            TextContextOptions options = new() { IncludeGrammarEvidence = true, IncludeNominalConstructions = true,
                IncludeAdditionalRoleHeuristics = true };
            (string Text, string Expected, string Marker)[] cases =
            [
                ("Биха били готов новите ми ученици.", "productive_predicative_agreement_mismatch@10:5", "ми"),
                ("Биха били готови новите ми ученици.", "", "ми"),
                ("Готов е новите и старите ученици.", "productive_predicative_agreement_mismatch@0:5|productive_morphology_agreement_mismatch@6:1", "и"),
                ("Готови са новите и старите ученици.", "", "и"),
                ("Готов са новите и старите ученици.", "productive_predicative_agreement_mismatch@0:5", "и"),
                ("Готови е новите и старите ученици.", "productive_morphology_agreement_mismatch@7:1", "и"),
                ("Биха ми били готови новите ученици.", "", ""),
                ("Биха ги били новите ученици.", "", ""),
                ("Готови са новите ученици и старите учители.", "", ""),
                ("Готови са синята и бялата кола.", "", ""),
                ("Синята и бялата кола са готови.", "", ""),
                ("😀. Биха били готов новите ми ученици.", "productive_predicative_agreement_mismatch@14:5", "ми")
            ];
            foreach ((string text, string expected, string markerText) in cases)
            {
                TextAnalysis direct = session.AnalyzeText(text, false, options, default);
                CollectionAssert.AreEqual(expected.Length == 0 ? [] : expected.Split('|'), direct.Diagnostics.Where(d =>
                    d.Code is "productive_predicative_agreement_mismatch" or "productive_attribute_agreement_mismatch" or FiniteCode)
                    .Select(d => $"{d.Code}@{d.Start}:{d.Length}").ToArray(), text);
                JsonElement raw = default;
                foreach (string format in new[] { HttpContract.RawFormat, SharedDonorResponse.AnalysisFormat })
                {
                    using JsonDocument encoded = await PostSharedSubject(client, version, text, format, options);
                    using JsonDocument restored = Restore(encoded);
                    JsonElement envelope = restored.RootElement;
                    Assert.AreEqual(version, envelope.GetProperty("apiVersion").GetString());
                    if (format == HttpContract.RawFormat) raw = envelope.Clone();
                    else Assert.IsTrue(SharedDonorResponseTests.SameJson(raw, envelope), text);
                    Assert.IsTrue(SharedDonorResponseTests.SameJson(JsonSerializer.SerializeToElement(direct, HttpContract.Json),
                        envelope.GetProperty("data")), text);
                }
                foreach (TextDiagnostic diagnostic in direct.Diagnostics.Where(d => d.Readings is not null))
                    foreach (TextReadingReference reference in diagnostic.Readings!)
                        Assert.IsTrue(reference.CompleteReadingIndex >= 0 && reference.CompleteReadingIndex <
                            Complete(raw.GetProperty("data"), reference.TokenIndex).GetArrayLength(), text);
                SyntaxTreeResult tree = SyntaxTreeProjection.Build(direct);
                if (markerText.Length == 0)
                {
                    Assert.IsFalse(tree.Edges.Any(e => e.Label == "nominal_possessive"), text);
                    if (text.Contains("синята", StringComparison.OrdinalIgnoreCase))
                        Assert.IsFalse(tree.Edges.Any(e => e.Qualification == "copular_disagreement_if_copular"), text);
                    continue;
                }
                int marker = direct.Tokens.Select((token, index) => (token, index)).Single(t => t.token.Text == markerText).index;
                TextSyntaxCandidate subject = direct.Syntax!.Sentences.SelectMany(s => s.Candidates).Single(c =>
                    c.Role == TextSyntaxRole.Subject && c.Start < direct.Tokens[marker].Start &&
                    c.Start + c.Length > direct.Tokens[marker].Start);
                Assert.IsFalse(subject.Targets.Any(t => t.TokenIndex == marker), text);
                Assert.IsTrue(subject.Context.Any(c => c.TokenIndex == marker && c.Readings.Count > 0), text);
                TextNominalPhrase phrase = direct.NominalConstructions!.Phrases.Single(p => p.Start == subject.Start && p.Length == subject.Length);
                Assert.IsFalse(phrase.ModifierTokenIndices.Contains(marker), text);
                Assert.AreEqual(markerText == "и", phrase.ConnectorTokenIndices.Contains(marker), text);
                if (markerText != "и")
                {
                    Assert.IsTrue(direct.Syntax.Sentences.SelectMany(s => s.Candidates).Any(c => c.Role == TextSyntaxRole.Possessive &&
                        c.Targets.Any(t => t.TokenIndex == marker && t.Readings.Count > 0)), text);
                    Assert.IsTrue(tree.Edges.Any(e => e.Label == "nominal_possessive" && e.From == phrase.HeadTokenIndex && e.To == marker), text);
                }
            }
            // 24 sequential requests per existing host; peer budget remains unchanged.
        });
    }

    [TestMethod, TestCategory("FullPackage"), DataRow("1"), DataRow("2")]
    public async Task Agreement_authority_keeps_lexical_ambiguity_and_all_finite_coordination_terminators_on_the_shared_wire(string version)
    {
        await ContextCompositionHttpTests.WithPackage(async (_, session, client) =>
        {
            const string copular = "grammar.agreement.copular_adjective.v1";
            TextContextOptions options = new() { IncludeGrammarEvidence = true, IncludeAdditionalRoleHeuristics = true,
                IncludeNominalConstructions = true };
            (string Text, int Start, int Length, string Kind)[] examples =
            [
                ("Те никога не биха били сляп.", 23, 4, "attested"),
                ("Биха били сляп те.", 10, 4, "attested"),
                ("Сляп биха били те.", 0, 4, "attested"),
                ("Те биха били слепи.", 13, 5, "attested"),
                ("Биха били сляп новите деца.", 10, 4, "attested"),
                ("Биха били интересна новите книги.", 10, 9, "unresolved"),
                ("Те биха били щастлив.", 13, 7, "unresolved"),
                ("Те биха били готово.", 13, 6, "unresolved"),
                ("Те биха били готов.", 13, 5, "mismatch"),
                ("Те биха били готови.", 13, 6, "compatible"),
                ("Учителят обяснява и записваме в тетрадките.", 20, 9, "shared"),
                ("Учителят обяснява и записваме в тетрадките!", 20, 9, "shared"),
                ("Учителят обяснява и записваме в тетрадките?", 20, 9, "shared"),
                ("Учителят обяснява и записваме в тетрадките", 20, 9, "shared")
            ];
            foreach ((string text, int start, int length, string kind) in examples)
            {
                TextAnalysis direct = session.AnalyzeText(text, false, options, default);
                JsonElement raw = default;
                foreach (string format in new[] { HttpContract.RawFormat, SharedDonorResponse.AnalysisFormat })
                {
                    using JsonDocument encoded = await PostSharedSubject(client, version, text, format, options);
                    using JsonDocument restored = Restore(encoded);
                    JsonElement envelope = restored.RootElement;
                    Assert.AreEqual(version, envelope.GetProperty("apiVersion").GetString());
                    if (format == HttpContract.RawFormat) raw = envelope.Clone();
                    else Assert.IsTrue(SharedDonorResponseTests.SameJson(raw, envelope), text);
                    Assert.IsTrue(SharedDonorResponseTests.SameJson(JsonSerializer.SerializeToElement(direct, HttpContract.Json),
                        envelope.GetProperty("data")), text);
                    if (kind == "shared") AssertSharedSubjectWire(envelope.GetProperty("data"), text, "20:9");
                }
                int target = direct.Tokens.Select((token, index) => (token, index))
                    .Single(t => t.token.Start == start && t.token.Length == length).index;
                Assert.AreEqual(direct.Tokens[target].Text, text.Substring(start, length));
                SyntaxTreeResult tree = SyntaxTreeProjection.Build(direct);
                if (kind is "attested" or "unresolved")
                {
                    Assert.IsFalse(direct.Diagnostics.Any(d => d.Code is "productive_predicative_agreement_mismatch" or
                        "productive_attribute_agreement_mismatch" or FiniteCode), text);
                    TextGrammarMatch match = direct.Grammar!.Matches.Single(m => m.RuleId == copular &&
                        m.DependentTokenIndices.SequenceEqual(new[] { target }));
                    Assert.AreEqual(TextGrammarAssessment.Ambiguous, match.Assessment, text);
                    Assert.AreEqual(kind == "attested" ? "competing_predicative_role" : "unresolved_lexical_object_role", match.Reason, text);
                    Assert.IsEmpty(match.Repairs, text);
                    Assert.IsTrue(tree.Edges.Any(e => e.To == target && e.RuleId == copular && e.Status == "ambiguous"), text);
                    Assert.AreEqual(match.Conflicts.Any(c => c.TokenIndex == target),
                        tree.Edges.Any(e => e.To == target && e.Qualification == "copular_disagreement_if_copular"), text);
                    Assert.IsTrue(tree.Edges.Where(e => e.Qualification is not null).All(e => e.To == target &&
                        match.Conflicts.Any(c => c.TokenIndex == e.To && c.ExpectedFrom.Any(r => r.TokenIndex == e.From))), text);
                    Assert.IsEmpty(tree.ConflictWarnings, text);
                    Assert.IsFalse(tree.Suggestions.Any(s => s.Source == "grammar"), text);
                }
                else if (kind == "shared")
                {
                    SyntaxTreeDiagnostic warning = tree.Diagnostics.Single(d => d.Code == FiniteCode);
                    Assert.AreEqual((start, length, SharedSubjectRule), (warning.Start, warning.Length, warning.RuleId), text);
                    Assert.IsFalse(tree.Suggestions.Any(s => s.RuleId == SharedSubjectRule), text);
                }
                else
                {
                    Assert.AreEqual(kind == "mismatch", direct.Diagnostics.Any(d =>
                        d.Code == "productive_predicative_agreement_mismatch" && d.Start == start && d.Length == length), text);
                    Assert.AreEqual(kind == "mismatch" ? TextGrammarAssessment.Mismatch : TextGrammarAssessment.Compatible,
                        direct.Grammar!.Matches.Single(m => m.RuleId == copular &&
                            m.DependentTokenIndices.SequenceEqual(new[] { target })).Assessment, text);
                }
            }
            // 28 requests per existing fixture host, within its unchanged default peer budget.
        });
    }

    [TestMethod, TestCategory("FullPackage"), DataRow("1"), DataRow("2")]
    public async Task Shared_subject_coordination_round_trips_conditional_warnings_original_ranges_and_controls(string version)
    {
        await ContextCompositionHttpTests.WithPackage(async (_, session, client) =>
        {
            TextContextOptions options = new() { IncludeAdditionalRoleHeuristics = true, IncludeGrammarEvidence = true };
            (string Text, string Ranges)[] examples =
            [
                ("Аз чета и пишем.", "10:5"),
                ("Аз чета и пишем", "10:5"),
                ("Аз чета и пишем!", "10:5"),
                ("Аз чета и пиш", ""),
                ("Аз чета и пиша.", ""),
                ("Аз чета и ние пишем.", ""),
                ("Аз чета и пишем ние.", ""),
                ("Аз чета и пишем и пеете.", "10:5|18:5"),
                ("😀. Аз чета и пишем.\r\nАз чета и пишем.", "14:5|32:5")
            ];
            foreach ((string text, string ranges) in examples)
            {
                JsonElement raw = default;
                foreach (string format in new[] { HttpContract.RawFormat, SharedDonorResponse.Format, SharedDonorResponse.AnalysisFormat })
                {
                    using JsonDocument encoded = await PostSharedSubject(client, version, text, format, options);
                    using JsonDocument restored = Restore(encoded);
                    JsonElement envelope = restored.RootElement;
                    Assert.AreEqual(version, envelope.GetProperty("apiVersion").GetString());
                    Assert.AreEqual(session.Provenance.ManifestSha256.ToLowerInvariant(),
                        envelope.GetProperty("package").GetProperty("manifestSha256").GetString()!.ToLowerInvariant());
                    if (format == HttpContract.RawFormat) raw = envelope.Clone();
                    else Assert.IsTrue(SharedDonorResponseTests.SameJson(raw, envelope),
                        "The existing shared wire formats must retain conditional identity and complete support references.");
                    JsonElement data = envelope.GetProperty("data");
                    TextAnalysis direct = session.AnalyzeText(text, false, options, default);
                    Assert.IsTrue(SharedDonorResponseTests.SameJson(JsonSerializer.SerializeToElement(direct, HttpContract.Json), data));
                    AssertSharedSubjectWire(data, text, ranges);
                    TextGrammarMatch[] matches = data.Deserialize<TextAnalysis>(HttpContract.Json)!.Grammar!.Matches
                        .Where(m => m.RuleId == SharedSubjectRule).ToArray();
                    Assert.AreEqual(ranges.Length == 0 ? 0 : ranges.Split('|').Length, matches.Length);
                    Assert.IsTrue(matches.All(m => m.Reason == SharedSubjectCondition && m.Repairs.Count == 0));
                }
            }
            foreach (TextContextOptions profile in new TextContextOptions[] { default, options with { IncludeAdditionalRoleHeuristics = false } })
            {
                using JsonDocument raw = await PostSharedSubject(client, version, "Аз чета и пишем.", HttpContract.RawFormat, profile);
                AssertSharedSubjectWire(raw.RootElement.GetProperty("data"), "Аз чета и пишем.", "10:5");
            }
            // 29 requests per existing fixture host, below its unchanged default peer budget.
        });
    }

    private static async Task<JsonDocument> PostSharedSubject(HttpClient client, string version, string text,
        string format, TextContextOptions options)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v" + version + "/analyze-text")
        {
            Content = new StringContent(JsonSerializer.Serialize(new
            {
                text, evidenceFormat = format, includeUnknownContextProperNames = false, context = options
            }, HttpContract.Json), Encoding.UTF8, "application/json")
        };
        using HttpResponseMessage response = await client.SendAsync(request);
        string body = await response.Content.ReadAsStringAsync();
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, body);
        return JsonDocument.Parse(body);
    }

    [TestMethod, TestCategory("FullPackage"), DataRow("1"), DataRow("2")]
    public async Task Shared_subject_coordination_impersonal_frames_and_questions_keep_bounded_wire_results(string version)
    {
        await ContextCompositionHttpTests.WithPackage(async (_, session, client) =>
        {
            TextContextOptions options = new() { IncludeGrammarEvidence = true };
            foreach ((string text, string ranges) in new[]
            {
                ("Аз чета и се стъмва.", ""),
                ("Аз чета и се съмва.", ""),
                ("Аз чета и се усмихваме.", "13:9"),
                ("Аз чета и пишем?", "10:5"),
                ("Стъмва се. Аз чета и пишем.", "21:5")
            })
            {
                JsonElement raw = default;
                foreach (string format in new[] { HttpContract.RawFormat, SharedDonorResponse.Format, SharedDonorResponse.AnalysisFormat })
                {
                    using JsonDocument encoded = await PostSharedSubject(client, version, text, format, options);
                    using JsonDocument restored = Restore(encoded);
                    JsonElement envelope = restored.RootElement;
                    if (format == HttpContract.RawFormat) raw = envelope.Clone();
                    else Assert.IsTrue(SharedDonorResponseTests.SameJson(raw, envelope));
                    JsonElement data = envelope.GetProperty("data");
                    Assert.IsTrue(SharedDonorResponseTests.SameJson(
                        JsonSerializer.SerializeToElement(session.AnalyzeText(text, false, options, default), HttpContract.Json), data));
                    AssertSharedSubjectWire(data, text, ranges);
                }
            }
        });
    }

    private static void AssertSharedSubjectWire(JsonElement data, string text, string ranges)
    {
        Assert.AreEqual(text, data.GetProperty("text").GetString());
        JsonElement[] warnings = data.GetProperty("diagnostics").EnumerateArray()
            .Where(d => d.GetProperty("ruleId").GetString() == SharedSubjectRule).ToArray();
        CollectionAssert.AreEqual(ranges.Length == 0 ? Array.Empty<string>() : ranges.Split('|'),
            warnings.Select(d => $"{d.GetProperty("start").GetInt32()}:{d.GetProperty("length").GetInt32()}").ToArray(), text);
        TextAnalysis actual = data.Deserialize<TextAnalysis>(HttpContract.Json)!;
        foreach (JsonElement warning in warnings)
        {
            Assert.AreEqual(FiniteCode, warning.GetProperty("code").GetString());
            Assert.AreEqual(JsonValueKind.Null, warning.GetProperty("projectedText").ValueKind);
            Assert.IsFalse(warning.TryGetProperty("graphReadings", out JsonElement graph) && graph.ValueKind != JsonValueKind.Null);
            int start = warning.GetProperty("start").GetInt32(), length = warning.GetProperty("length").GetInt32();
            int target = actual.Tokens.Select((t, i) => (t, i)).Single(p => p.t.Start == start && p.t.Length == length).i;
            TextContextCandidate candidate = actual.Context!.Sentences.SelectMany(s => s.Candidates).Single(c =>
                c.PredicateTokenIndex == target && c.EvidenceCodes.Contains(SharedSubjectCondition));
            Assert.IsFalse(candidate.Selectable);
            TextContextRoleSelection subject = candidate.Roles.Single(r => r.Role == TextContextRole.Subject);
            SentenceSpan sentence = actual.Sentences.Single(s => start >= s.Start && start < s.Start + s.Length);
            Assert.AreEqual(actual.Tokens.First(t => t.Kind == TokenKind.Word && t.Start >= sentence.Start).Start, subject.Start);
            Assert.AreEqual(actual.Tokens[target].Text, text.Substring(start, length));
            JsonElement[] references = warning.GetProperty("readings").EnumerateArray().ToArray();
            Assert.IsTrue(references.Any(r => r.GetProperty("tokenIndex").GetInt32() == target));
            Assert.IsTrue(references.Any(r => r.GetProperty("tokenIndex").GetInt32() == subject.TokenIndex));
            foreach (JsonElement reference in references)
            {
                int token = reference.GetProperty("tokenIndex").GetInt32();
                int index = reference.GetProperty("completeReadingIndex").GetInt32();
                JsonElement rows = Complete(data, token);
                Assert.IsTrue(index >= 0 && index < rows.GetArrayLength());
                Assert.IsTrue(actual.Tokens[token].Start >= sentence.Start &&
                    actual.Tokens[token].Start + actual.Tokens[token].Length <= sentence.Start + sentence.Length);
                if (token == target) Assert.AreEqual("Finite", rows[index].GetProperty("features").GetProperty("verbForm").GetString());
            }
        }
    }

    // Independent profile4/premeasurement literals; no current result generates a gold count/span/ref.
    // One existing full-package fixture host, sequential28POSTs, below default30 peer budget.
    [TestMethod, TestCategory("FullPackage")]
    public async Task Exact_agreement_warnings_and_controls_keep_original_wire_ranges_complete_refs_and_old_selection()
    {
        await ContextCompositionHttpTests.WithPackage(async (unusedHost, session, client) =>
        {
            Assert.AreEqual("bglang-neutral:36b0b69685d6d3e9", session.Provenance.PackageId);
            Assert.AreEqual("451e4f1bd85030d3c8d888084412644933ad6831b1314b4ee5106b4cd27963e7", session.Provenance.ManifestSha256.ToLowerInvariant());
            Example[] examples =
            [
                new("Аз чете.", "productive_morphology_agreement_mismatch", 1, 3, 4, "0:0|1:0|1:1|1:2", "Ambiguous", 0, "Abstained"),
                new("Те спи.", "productive_morphology_agreement_mismatch", 1, 3, 3, "0:0|1:1", "Ambiguous", 0, "Abstained"),
                new("Децата играе.", "productive_morphology_agreement_mismatch", 1, 7, 5, "0:0|1:0", "", 0, "SourceScan"),
                new("Малкият дете плаче.", "productive_attribute_agreement_mismatch", 0, 0, 7, "0:0|1:0", "", 0, "SourceScan"),
                new("Високите дървета шуми.", "productive_morphology_agreement_mismatch", 2, 17, 4, "1:1|2:2", "Ambiguous", 0, "Abstained"),
                new("Аз работи.", "productive_morphology_agreement_mismatch", 1, 3, 6, "0:0|1:2|1:3|1:4", "Ambiguous", 0, "Abstained"),
                new("Ти чете.", "", -1, -1, 0, "", "Selected", 2, "Selected"),
                new("Ти работи.", "", -1, -1, 0, "", "Selected", 2, "Selected"),
                new("Той работи.", "", -1, -1, 0, "", "Selected", 2, "Selected"),
                new("Новите деца играят.", "", -1, -1, 0, "", "", 0, "SourceScan"),
            ];
            int posted = 0;
            foreach (string version in new[] { "1", "2" })
            {
                foreach (Example example in examples)
                {
                    TextAnalysis direct = session.AnalyzeText(example.Text, false,
                        new() { IncludeAdditionalRoleHeuristics = true }, default);
                    using JsonDocument raw = await Post(client, version, example.Text, HttpContract.RawFormat); posted++;
                    AssertEnvelope(raw.RootElement, version, example.Text);
                    JsonElement data = raw.RootElement.GetProperty("data");
                    Assert.IsTrue(SharedDonorResponseTests.SameJson(JsonSerializer.SerializeToElement(direct, HttpContract.Json), data),
                        "The entire wire text/complete inventory/context/syntax/diagnostic data must equal the direct public result.");
                    AssertCase(data, example);
                    if (example.Text is "Малкият дете плаче." or "Аз работи.")
                    {
                        using JsonDocument encoded = await Post(client, version, example.Text, SharedDonorResponse.AnalysisFormat); posted++;
                        using JsonDocument restored = Restore(encoded);
                        Assert.IsTrue(SharedDonorResponseTests.SameJson(raw.RootElement, restored.RootElement),
                            "Shared-analysis reconstruction must preserve the entire raw envelope and exact support indices.");
                        AssertCase(restored.RootElement.GetProperty("data"), example);
                    }
                }
                const string unicode = "😀. Аз чете.\r\nАз чете.";
                using (JsonDocument raw = await Post(client, version, unicode, HttpContract.RawFormat))
                {
                    posted++; AssertEnvelope(raw.RootElement, version, unicode);
                    JsonElement data = raw.RootElement.GetProperty("data");
                    JsonElement[] diagnostics = Exact(data);
                    Assert.HasCount(2, diagnostics);
                    AssertDiagnostic(data, diagnostics[0], new(unicode, FiniteCode, 3, 7, 4, "2:0|3:0|3:1|3:2", "", 0, ""));
                    AssertDiagnostic(data, diagnostics[1], new(unicode, FiniteCode, 6, 17, 4, "5:0|6:0|6:1|6:2", "", 0, ""));
                    JsonElement[] occurrences = data.GetProperty("readingInventory").GetProperty("occurrences").EnumerateArray().ToArray();
                    Assert.AreEqual(occurrences.Single(o => o.GetProperty("tokenIndex").GetInt32() == 2).GetProperty("readingSetIndex").GetInt32(),
                        occurrences.Single(o => o.GetProperty("tokenIndex").GetInt32() == 5).GetProperty("readingSetIndex").GetInt32());
                    Assert.AreEqual(occurrences.Single(o => o.GetProperty("tokenIndex").GetInt32() == 3).GetProperty("readingSetIndex").GetInt32(),
                        occurrences.Single(o => o.GetProperty("tokenIndex").GetInt32() == 6).GetProperty("readingSetIndex").GetInt32());
                }
                using (JsonDocument raw = await Post(client, version, "Аз го четем.", HttpContract.RawFormat))
                {
                    posted++; JsonElement data = raw.RootElement.GetProperty("data"); Assert.IsEmpty(Exact(data));
                    JsonElement old = data.GetProperty("diagnostics").EnumerateArray().Single(d =>
                        d.GetProperty("code").GetString() == "pronoun_verb_agreement_mismatch");
                    Assert.AreEqual((6, 5, "pronoun_verb_agreement"),
                        (old.GetProperty("start").GetInt32(), old.GetProperty("length").GetInt32(), old.GetProperty("ruleId").GetString()));
                    Assert.IsFalse(old.TryGetProperty("readings", out _)); Assert.IsFalse(old.TryGetProperty("graphReadings", out _));
                    Assert.AreEqual(JsonValueKind.Null, old.GetProperty("projectedText").ValueKind);
                }
            }
            Assert.AreEqual(28, posted, "Batch stays within the existing fixture peer budget; no new host/rate framework.");
        });
    }

    private static void AssertEnvelope(JsonElement envelope, string version, string text)
    {
        Assert.AreEqual(version, envelope.GetProperty("apiVersion").GetString());
        Assert.AreEqual("451e4f1bd85030d3c8d888084412644933ad6831b1314b4ee5106b4cd27963e7",
            envelope.GetProperty("package").GetProperty("manifestSha256").GetString()!.ToLowerInvariant());
        Assert.AreEqual(text, envelope.GetProperty("data").GetProperty("text").GetString());
    }
    private static JsonElement[] Exact(JsonElement data) => data.GetProperty("diagnostics").EnumerateArray()
        .Where(d => d.GetProperty("ruleId").ValueKind == JsonValueKind.String && d.GetProperty("ruleId").GetString() == Rule).ToArray();
    private static void AssertCase(JsonElement data, Example example)
    {
        Assert.AreEqual(example.Text, data.GetProperty("text").GetString());
        JsonElement[] warnings = Exact(data); Assert.HasCount(example.Code.Length == 0 ? 0 : 1, warnings, example.Text);
        if (warnings.Length != 0) AssertDiagnostic(data, warnings.Single(), example);
        JsonElement context = data.GetProperty("context").GetProperty("sentences")[0];
        Assert.AreEqual(example.ContextStatus, context.GetProperty("status").ValueKind == JsonValueKind.Null ? "" : context.GetProperty("status").GetString());
        Assert.AreEqual(example.SelectedRoles, context.GetProperty("selectedRoles").GetArrayLength());
        foreach (JsonElement candidate in context.GetProperty("candidates").EnumerateArray().Where(c =>
            c.GetProperty("authorityLane").ValueKind == JsonValueKind.String && c.GetProperty("authorityLane").GetString() == Rule))
            Assert.IsFalse(candidate.GetProperty("selectable").GetBoolean());
        Assert.AreEqual(example.SyntaxRoute, data.GetProperty("syntax").GetProperty("sentences")[0].GetProperty("route").GetString());
        if (example.Text is "Ти работи." or "Той работи." or "Аз работи.")
        {
            JsonElement rows = Complete(data, 1); Assert.AreEqual(5, rows.GetArrayLength());
            Assert.AreEqual("Noun", rows[0].GetProperty("features").GetProperty("partOfSpeech").GetString());
            Assert.AreEqual("Imperative", rows[1].GetProperty("features").GetProperty("verbForm").GetString());
            Assert.AreEqual("Second", rows[2].GetProperty("features").GetProperty("person").GetString());
            Assert.AreEqual("Aorist", rows[2].GetProperty("features").GetProperty("tense").GetString());
            Assert.AreEqual("Third", rows[3].GetProperty("features").GetProperty("person").GetString());
            Assert.AreEqual("Aorist", rows[3].GetProperty("features").GetProperty("tense").GetString());
            Assert.AreEqual("Present", rows[4].GetProperty("features").GetProperty("tense").GetString());
        }
        if (example.Text == "Те спи.")
        {
            JsonElement subject = Complete(data, 0); Assert.AreEqual(3, subject.GetArrayLength());
            Assert.AreEqual("Third", subject[0].GetProperty("features").GetProperty("person").GetString());
            Assert.AreEqual("Plural", subject[0].GetProperty("features").GetProperty("number").GetString());
            Assert.AreEqual("Particle", subject[1].GetProperty("features").GetProperty("partOfSpeech").GetString());
            Assert.AreEqual("Accusative", subject[2].GetProperty("features").GetProperty("case").GetString());
            Assert.IsTrue(subject[2].GetProperty("features").GetProperty("isShortForm").GetBoolean());
            Assert.IsTrue(subject[2].GetProperty("features").GetProperty("hasUnrecognizedFeatures").GetBoolean());
            JsonElement predicate = Complete(data, 1); Assert.AreEqual(2, predicate.GetArrayLength());
            Assert.AreEqual("Imperative", predicate[0].GetProperty("features").GetProperty("verbForm").GetString());
            Assert.AreEqual("Finite", predicate[1].GetProperty("features").GetProperty("verbForm").GetString());
        }
        if (example.Text == "Високите дървета шуми.")
        {
            JsonElement head = Complete(data, 1); Assert.AreEqual(2, head.GetArrayLength());
            Assert.AreEqual("unknown:500", head[0].GetProperty("raw").GetProperty("partOfSpeech").GetString());
            Assert.IsTrue(head[0].GetProperty("features").GetProperty("hasUnrecognizedFeatures").GetBoolean());
            Assert.AreEqual("Noun", head[1].GetProperty("features").GetProperty("partOfSpeech").GetString());
            Assert.AreEqual("Plural", head[1].GetProperty("features").GetProperty("number").GetString());
            JsonElement predicate = Complete(data, 2); Assert.AreEqual(3, predicate.GetArrayLength());
            Assert.AreEqual("Noun", predicate[0].GetProperty("features").GetProperty("partOfSpeech").GetString());
            Assert.AreEqual("Imperative", predicate[1].GetProperty("features").GetProperty("verbForm").GetString());
            Assert.AreEqual("Finite", predicate[2].GetProperty("features").GetProperty("verbForm").GetString());
        }
        if (example.Text is "Ти чете." or "Аз чете.")
        {
            JsonElement rows = Complete(data, 1); Assert.AreEqual(3, rows.GetArrayLength());
            Assert.AreEqual("Second", rows[0].GetProperty("features").GetProperty("person").GetString());
            Assert.AreEqual("Aorist", rows[0].GetProperty("features").GetProperty("tense").GetString());
        }
    }
    private static void AssertDiagnostic(JsonElement data, JsonElement warning, Example example)
    {
        Assert.AreEqual(Rule, warning.GetProperty("ruleId").GetString());
        Assert.AreEqual(example.Code, warning.GetProperty("code").GetString());
        Assert.AreEqual((example.Start, example.Length), (warning.GetProperty("start").GetInt32(), warning.GetProperty("length").GetInt32()));
        JsonElement target = data.GetProperty("tokens")[example.Target];
        Assert.AreEqual((example.Start, example.Length), (target.GetProperty("start").GetInt32(), target.GetProperty("length").GetInt32()));
        Assert.AreEqual(target.GetProperty("text").GetString(), example.Text.Substring(example.Start, example.Length));
        Assert.AreEqual(JsonValueKind.Null, warning.GetProperty("projectedText").ValueKind);
        Assert.IsFalse(warning.TryGetProperty("graphReadings", out JsonElement graph) && graph.ValueKind != JsonValueKind.Null,
            "Exact diagnostics allow omitted/null graph support, never an empty or fabricated graph array.");
        JsonElement[] references = warning.GetProperty("readings").EnumerateArray().ToArray();
        Assert.AreEqual(example.References, string.Join('|', references.Select(r => r.GetProperty("tokenIndex").GetInt32() + ":" + r.GetProperty("completeReadingIndex").GetInt32())));
        foreach (JsonElement reference in references)
        {
            CollectionAssert.AreEquivalent(new[] { "tokenIndex", "completeReadingIndex" }, reference.EnumerateObject().Select(p => p.Name).ToArray());
            Assert.IsFalse(reference.TryGetProperty("readingIndex", out _));
            int token = reference.GetProperty("tokenIndex").GetInt32(), index = reference.GetProperty("completeReadingIndex").GetInt32();
            JsonElement rows = Complete(data, token); Assert.IsTrue(index >= 0 && index < rows.GetArrayLength());
            if (example.Code == FiniteCode && token == example.Target)
                Assert.AreEqual("Finite", rows[index].GetProperty("features").GetProperty("verbForm").GetString());
        }
    }
    private static JsonElement Complete(JsonElement data, int token)
    {
        JsonElement inventory = data.GetProperty("readingInventory");
        JsonElement occurrence = inventory.GetProperty("occurrences").EnumerateArray().Single(o => o.GetProperty("tokenIndex").GetInt32() == token);
        JsonElement set = inventory.GetProperty("sets")[occurrence.GetProperty("readingSetIndex").GetInt32()];
        return set.GetProperty("supportReadings").ValueKind == JsonValueKind.Array ? set.GetProperty("supportReadings") : set.GetProperty("canonicalReadings");
    }
    private static async Task<JsonDocument> Post(HttpClient client, string version, string text, string format)
    {
        var body = new Dictionary<string, object?> { ["text"] = text, ["evidenceFormat"] = format,
            ["context"] = new { includeAdditionalRoleHeuristics = true } };
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v" + version + "/analyze-text")
        { Content = new StringContent(JsonSerializer.Serialize(body, HttpContract.Json), Encoding.UTF8, "application/json") };
        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        byte[] bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, Encoding.UTF8.GetString(bytes));
        return JsonDocument.Parse(bytes);
    }

    // A separate full-package host keeps the existing agreement method's 28-request budget unchanged.
    [TestMethod, TestCategory("FullPackage")]
    public async Task Spelling_context_preserves_raw_fuzzy_wire_and_original_complete_noun_references()
    {
        await ContextCompositionHttpTests.WithPackage(async (unusedHost, session, client) =>
        {
            Assert.AreEqual("bglang-neutral:36b0b69685d6d3e9", session.Provenance.PackageId);
            Assert.AreEqual("451e4f1bd85030d3c8d888084412644933ad6831b1314b4ee5106b4cd27963e7", session.Provenance.ManifestSha256.ToLowerInvariant());
            IReadOnlyList<FuzzyMatch> rawFind = session.FindSimilar("друфа", 2, 10);
            Assert.HasCount(10, rawFind); Assert.AreEqual(5, rawFind.Count(a => a.Distance == 1));
            Assert.AreEqual(("друга", 1), (rawFind[0].Form, rawFind[0].Distance));
            Assert.HasCount(1, rawFind[0].Readings);
            MorphologicalFeatures adjective = rawFind[0].Readings[0].Features;
            Assert.AreEqual(MorphologicalPartOfSpeech.Adjective, adjective.PartOfSpeech);
            Assert.AreEqual(MorphologicalNumber.Singular, adjective.Number); Assert.AreEqual(MorphologicalGender.Feminine, adjective.Gender);
            JsonElement rawFindJson = JsonSerializer.SerializeToElement(rawFind, HttpContract.Json);
            JsonElement nounBefore = JsonSerializer.SerializeToElement(session.Lookup("дума", LookupMode.Exact, 256)
                .Select(r => new TextReadingSnapshot(r, r.Features)).ToArray(), HttpContract.Json);
            string[] texts = [ "Това е друфа дума", "Това е друга дума", "Това е дру", "Друфа", "Това е друфа дом",
                "😀 Това е друфа дума", "Това е друфа дума. Друфа" ];
            int posted = 0;
            foreach (string version in new[] { "1", "2" })
            {
                foreach (string text in texts)
                {
                    TextAnalysis direct = session.AnalyzeText(text, true, new() { IncludeAdditionalRoleHeuristics = true }, default);
                    using JsonDocument raw = await PostSpelling(version, text, HttpContract.RawFormat); posted++;
                    AssertEnvelope(raw.RootElement, version, text);
                    JsonElement data = raw.RootElement.GetProperty("data");
                    Assert.IsTrue(SharedDonorResponseTests.SameJson(JsonSerializer.SerializeToElement(direct, HttpContract.Json), data));
                    Assert.IsFalse(data.GetProperty("diagnostics").EnumerateArray().Any(d =>
                        d.GetProperty("code").GetString() == "spelling_unknown_word_unique_distance_one_candidate"));
                    JsonElement[] words = data.GetProperty("spelling").GetProperty("words").EnumerateArray().ToArray();
                    foreach (JsonElement word in words)
                    {
                        JsonElement search = word.GetProperty("search"); Assert.AreEqual(JsonValueKind.String, search.ValueKind);
                        if (search.GetString() != "Completed") continue;
                        string query = word.GetProperty("normalizedQuery").GetString()!;
                        JsonElement expectedRaw = query == "друфа" ? rawFindJson : JsonSerializer.SerializeToElement(session.FindSimilar(query, 2, 10), HttpContract.Json);
                        Assert.IsTrue(SharedDonorResponseTests.SameJson(expectedRaw, word.GetProperty("alternatives")),
                            "The wire keeps the ordinary FindSimilar order and every raw candidate reading field.");
                    }
                    if (text is "Това е друфа дума" or "😀 Това е друфа дума" or "Това е друфа дума. Друфа")
                    {
                        JsonElement word = words.Single(w => w.GetProperty("text").GetString() == "друфа");
                        int token = word.GetProperty("tokenIndex").GetInt32();
                        AssertSupport(data, word, text.StartsWith("😀", StringComparison.Ordinal) ? 10 : 7, token + 1);
                        if (text == "Това е друфа дума")
                        {
                            Assert.AreEqual(2, token);
                            using JsonDocument encoded = await PostSpelling(version, text, SharedDonorResponse.AnalysisFormat); posted++;
                            using JsonDocument restored = Restore(encoded);
                            Assert.IsTrue(SharedDonorResponseTests.SameJson(raw.RootElement, restored.RootElement),
                                "Shared encoding preserves contextual assessment strings and original candidate/noun indices.");
                            JsonElement restoredData = restored.RootElement.GetProperty("data");
                            JsonElement restoredWord = restoredData.GetProperty("spelling").GetProperty("words")[2];
                            AssertSupport(restoredData, restoredWord, 7, 3);
                        }
                        if (text == "Това е друфа дума. Друфа")
                        {
                            JsonElement[] occurrences = words.Where(w => w.GetProperty("normalizedQuery").GetString() == "друфа").ToArray();
                            Assert.HasCount(2, occurrences);
                            Assert.IsTrue(SharedDonorResponseTests.SameJson(occurrences[0].GetProperty("alternatives"), occurrences[1].GetProperty("alternatives")));
                            Assert.IsFalse(occurrences[1].TryGetProperty("contextualCandidates", out _),
                                "A shared normalized fuzzy cache cannot copy context to a different original occurrence.");
                        }
                    }
                    else if (text == "Това е друга дума")
                    {
                        Assert.AreEqual("NotRequestedKnown", words[2].GetProperty("search").GetString());
                        Assert.AreEqual(0, words[2].GetProperty("alternatives").GetArrayLength());
                        Assert.IsFalse(words[2].TryGetProperty("contextualCandidates", out _)); AssertNoun(data, 3);
                        Assert.IsTrue(data.GetProperty("tokens")[2].GetProperty("analysis").GetProperty("isKnown").GetBoolean());
                    }
                    else if (text == "Това е дру")
                    {
                        Assert.AreEqual("Completed", words[2].GetProperty("search").GetString());
                        Assert.IsFalse(words[2].TryGetProperty("contextualCandidates", out _));
                        Assert.IsFalse(data.GetProperty("tokens")[2].GetProperty("analysis").GetProperty("isKnown").GetBoolean());
                    }
                    else if (text == "Друфа")
                    {
                        Assert.AreEqual("Completed", words[0].GetProperty("search").GetString());
                        Assert.IsFalse(words[0].TryGetProperty("contextualCandidates", out _));
                        Assert.IsFalse(data.GetProperty("tokens")[0].GetProperty("analysis").GetProperty("isKnown").GetBoolean());
                        Assert.IsTrue(data.GetProperty("properNames").GetProperty("unresolvedContextTokens").EnumerateArray().Any(t =>
                            t.GetProperty("tokenIndex").GetInt32() == 0 && t.GetProperty("reason").GetString() == "sentence-initial-context-insufficient"));
                    }
                    else
                    {
                        Assert.AreEqual("Това е друфа дом", text);
                        // Prospective negative; no invented package-specific дом count, tag or reading index.
                        if (words[2].TryGetProperty("contextualCandidates", out JsonElement contextual))
                        {
                            JsonElement candidate = contextual.EnumerateArray().Single(c => c.GetProperty("alternativeIndex").GetInt32() == 0);
                            Assert.AreEqual(JsonValueKind.String, candidate.GetProperty("assessment").ValueKind);
                            Assert.AreNotEqual("Supported", candidate.GetProperty("assessment").GetString());
                            Assert.AreEqual(0, candidate.GetProperty("matches").GetArrayLength());
                        }
                        JsonElement domRows = JsonSerializer.SerializeToElement(session.Lookup("дом", LookupMode.Exact, 256)
                            .Select(r => new TextReadingSnapshot(r, r.Features)).ToArray(), HttpContract.Json);
                        Assert.IsTrue(SharedDonorResponseTests.SameJson(domRows, Complete(data, 3)));
                    }
                }
            }
            Assert.AreEqual(16, posted, "Separate spelling host stays below the existing 30-request peer budget.");
            Assert.IsTrue(SharedDonorResponseTests.SameJson(rawFindJson, JsonSerializer.SerializeToElement(session.FindSimilar("друфа", 2, 10), HttpContract.Json)));

            async Task<JsonDocument> PostSpelling(string version, string text, string format)
            {
                var body = new Dictionary<string, object?> { ["text"] = text, ["evidenceFormat"] = format,
                    ["includeUnknownContextProperNames"] = true, ["context"] = new { includeAdditionalRoleHeuristics = true } };
                using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v" + version + "/analyze-text")
                { Content = new StringContent(JsonSerializer.Serialize(body, HttpContract.Json), Encoding.UTF8, "application/json") };
                using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
                byte[] bytes = await response.Content.ReadAsByteArrayAsync();
                Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, Encoding.UTF8.GetString(bytes)); return JsonDocument.Parse(bytes);
            }
            void AssertNoun(JsonElement data, int nounToken)
            {
                JsonElement rows = Complete(data, nounToken); Assert.IsTrue(SharedDonorResponseTests.SameJson(nounBefore, rows));
                Assert.AreEqual(4, rows.GetArrayLength());
                CollectionAssert.AreEqual(new[] { "Съществително:41,Женски", "Глагол:186ti,2л.,Минало_свършено",
                    "Глагол:186ti,3л.,Минало_свършено", "Глагол:186ti,3л.,Сегашно" },
                    rows.EnumerateArray().Select(r => r.GetProperty("raw").GetProperty("partOfSpeech").GetString()).ToArray());
                JsonElement noun = rows[0].GetProperty("features"); Assert.AreEqual("Noun", noun.GetProperty("partOfSpeech").GetString());
                Assert.AreEqual("Singular", noun.GetProperty("number").GetString()); Assert.AreEqual("Feminine", noun.GetProperty("gender").GetString());
                Assert.IsTrue(rows.EnumerateArray().Skip(1).All(r => r.GetProperty("features").GetProperty("partOfSpeech").GetString() == "Verb"));
            }
            void AssertSupport(JsonElement data, JsonElement word, int expectedStart, int nounToken)
            {
                Assert.AreEqual("Completed", word.GetProperty("search").GetString());
                Assert.AreEqual(("друфа", expectedStart, 5), (word.GetProperty("text").GetString(), word.GetProperty("start").GetInt32(), word.GetProperty("length").GetInt32()));
                JsonElement token = data.GetProperty("tokens")[word.GetProperty("tokenIndex").GetInt32()];
                Assert.AreEqual((expectedStart, 5), (token.GetProperty("start").GetInt32(), token.GetProperty("length").GetInt32()));
                Assert.AreEqual("друфа", data.GetProperty("text").GetString()!.Substring(expectedStart, 5));
                JsonElement alternatives = word.GetProperty("alternatives"); Assert.AreEqual(10, alternatives.GetArrayLength());
                Assert.AreEqual(5, alternatives.EnumerateArray().Count(a => a.GetProperty("distance").GetInt32() == 1));
                Assert.IsTrue(SharedDonorResponseTests.SameJson(rawFindJson, alternatives));
                Assert.AreEqual("друга", alternatives[0].GetProperty("form").GetString());
                Assert.AreEqual("Прилагателно:76,Женски", alternatives[0].GetProperty("readings")[0].GetProperty("partOfSpeech").GetString());
                JsonElement[] contextual = word.GetProperty("contextualCandidates").EnumerateArray().ToArray(); Assert.HasCount(10, contextual);
                CollectionAssert.AreEqual(Enumerable.Range(0, 10).ToArray(), contextual.Select(c => c.GetProperty("alternativeIndex").GetInt32()).ToArray());
                JsonElement candidate = contextual.Single(c => c.GetProperty("alternativeIndex").GetInt32() == 0);
                Assert.AreEqual(JsonValueKind.String, candidate.GetProperty("assessment").ValueKind);
                Assert.AreEqual("Supported", candidate.GetProperty("assessment").GetString());
                JsonElement[] matches = candidate.GetProperty("matches").EnumerateArray().ToArray(); Assert.HasCount(1, matches);
                CollectionAssert.AreEquivalent(new[] { "candidateReadingIndex", "followingNounReading" }, matches[0].EnumerateObject().Select(p => p.Name).ToArray());
                Assert.AreEqual(0, matches[0].GetProperty("candidateReadingIndex").GetInt32());
                JsonElement reference = matches[0].GetProperty("followingNounReading");
                CollectionAssert.AreEquivalent(new[] { "tokenIndex", "completeReadingIndex" }, reference.EnumerateObject().Select(p => p.Name).ToArray());
                Assert.AreEqual((nounToken, 0), (reference.GetProperty("tokenIndex").GetInt32(), reference.GetProperty("completeReadingIndex").GetInt32()));
                AssertNoun(data, nounToken);
            }
        });
    }

    [TestMethod, TestCategory("FullPackage"), DataRow("1"), DataRow("2")]
    public async Task Lookup_bound_primary_clauses_roundtrip_valid_analysis_and_original_diagnostics_over_both_apis(string version)
    {
        await ContextCompositionHttpTests.WithPackage(async (_, session, client) =>
        {
            (string Text, string Code, string? Target)[] cases =
            [
                ("Къща-музей отвори, а новата книга е интересен.", "productive_predicative_agreement_mismatch", "интересен"),
                ("Къща-музей отвори, а новата книга е интересна.", "productive_predicative_agreement_mismatch", null),
                ("Вагон-ресторантът работи, а новата книга е интересен.", "productive_predicative_agreement_mismatch", "интересен"),
                ("Каравелови дойдоха, а новата книга е интересен.", "productive_predicative_agreement_mismatch", "интересен"),
                ("Къща-музей отвори, а новият книга пътува.", "productive_attribute_agreement_mismatch", "новият")
            ];
            foreach (TextContextOptions options in new TextContextOptions[]
                { default, new() { IncludeAdditionalRoleHeuristics = true, IncludeGrammarEvidence = true } })
            foreach (var item in cases)
            {
                using JsonDocument encoded = await PostSharedSubject(client, version, item.Text, HttpContract.RawFormat, options);
                JsonElement data = encoded.RootElement.GetProperty("data");
                TextAnalysis actual = data.Deserialize<TextAnalysis>(HttpContract.Json)!;
                Assert.AreEqual(item.Text, actual.Text);
                Assert.IsTrue(actual.Validation!.Available);
                Assert.IsTrue(SharedDonorResponseTests.SameJson(data, JsonSerializer.SerializeToElement(
                    session.AnalyzeText(item.Text, false, options, default), HttpContract.Json)));
                TextDiagnostic[] warnings = actual.Diagnostics.Where(d => d.Code == item.Code).ToArray();
                Assert.HasCount(item.Target is null ? 0 : 1, warnings, item.Text);
                if (item.Target is null) continue;
                TextDiagnostic warning = warnings.Single();
                Assert.AreEqual((item.Text.LastIndexOf(item.Target, StringComparison.Ordinal), item.Target.Length),
                    (warning.Start, warning.Length));
                int target = actual.Tokens.Select((token, index) => (token, index)).Single(row =>
                    row.token.Start == warning.Start && row.token.Length == warning.Length).index;
                Assert.AreEqual(item.Target, actual.Tokens[target].Text);
                Assert.IsNotNull(warning.Readings);
                Assert.IsTrue(warning.Readings.Any(reference => reference.TokenIndex == target));
                foreach (TextReadingReference reference in warning.Readings)
                {
                    TextReadingOccurrence occurrence = actual.ReadingInventory!.Occurrences.Single(row => row.TokenIndex == reference.TokenIndex);
                    Assert.IsTrue(reference.CompleteReadingIndex >= 0 && reference.CompleteReadingIndex <
                        actual.ReadingInventory.Sets[occurrence.ReadingSetIndex].ResolvedReadings.Count);
                }
            }
        });
    }

    [TestMethod, TestCategory("FullPackage")]
    public async Task Live_demo_agreement_and_active_participle_cases_roundtrip_over_v2_analyze_text()
    {
        await ContextCompositionHttpTests.WithPackage(async (_, _, client) =>
        {
            (string Text, string? ExpectedCode, string? ExpectedTarget)[] cases =
            [
                ("Моят сестра чете.", "productive_attribute_agreement_mismatch", "Моят"),
                ("Два книги са на масата.", "productive_attribute_agreement_mismatch", "Два"),
                ("Две стола са тук.", "productive_attribute_agreement_mismatch", "Две"),
                ("Вие работя тук.", "productive_morphology_agreement_mismatch", "работя"),
                ("Жените влезе в залата.", "productive_morphology_agreement_mismatch", "влезе"),
                ("Мария и Иван дойде.", "productive_morphology_agreement_mismatch", "дойде"),
                ("Малката книга пътувам с мен.", "productive_morphology_agreement_mismatch", "пътувам"),
                ("Малката книга пътувам с мен", "productive_morphology_agreement_mismatch", "пътувам"),
                ("Ех, малката книга пътувам с мен, разбира се.", "productive_morphology_agreement_mismatch", "пътувам"),
                ("Човека пее.", "full_article_expected_for_subject_candidate", "Човека"),
                ("Ех, човека пее, разбира се.", "full_article_expected_for_subject_candidate", "човека"),
                ("Детето е паднал.", "productive_predicative_agreement_mismatch", "паднал"),
                ("Ех, детето е паднал, разбира се.", "productive_predicative_agreement_mismatch", "паднал"),
                ("Момичето се е върнал.", "productive_predicative_agreement_mismatch", "върнал"),
                ("Купих два столове.", "quantified_noun_form_mismatch", "столове"),
                ("Малката книга пътува с мен.", null, null),
                ("Малката книга четем.", null, null),
                ("Човека бие.", null, null),
                ("Коня храни.", null, null),
                ("Коня язди.", null, null),
                ("Коня ще язди.", null, null),
                ("Писмото е написал Иван.", null, null),
                ("Книгата е прочел вчера.", null, null),
                ("Двама души чакат пред входа.", null, null)
            ];

            foreach (var item in cases)
            {
                var body = new Dictionary<string, object?>
                {
                    ["text"] = item.Text,
                    ["evidenceFormat"] = "shared-analyses-v1",
                    ["includeUnknownContextProperNames"] = true,
                    ["context"] = new
                    {
                        includeAdditionalRoleHeuristics = true,
                        includeSubordinateCommaDiagnostics = true,
                        includeFragmentDiagnostics = true,
                        includeSpacingDiagnostics = true,
                        includeWordConstructions = true,
                        includeNominalConstructions = true,
                        includeGrammarEvidence = true
                    }
                };
                using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v2/analyze-text")
                {
                    Content = new StringContent(JsonSerializer.Serialize(body, HttpContract.Json), Encoding.UTF8, "application/json")
                };
                using HttpResponseMessage response = await client.SendAsync(request);
                string raw = await response.Content.ReadAsStringAsync();
                Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, raw);
                using JsonDocument doc = JsonDocument.Parse(raw);
                JsonElement data = doc.RootElement.GetProperty("data");
                Assert.IsTrue(data.GetProperty("validation").GetProperty("available").GetBoolean(), item.Text);

                JsonElement[] diagnostics = data.GetProperty("diagnostics").EnumerateArray().ToArray();
                if (item.ExpectedCode is not null)
                {
                    JsonElement match = diagnostics.FirstOrDefault(d => d.GetProperty("code").GetString() == item.ExpectedCode);
                    Assert.AreNotEqual(JsonValueKind.Undefined, match.ValueKind, $"{item.Text} -> {raw}");
                    int start = match.GetProperty("start").GetInt32(), length = match.GetProperty("length").GetInt32();
                    Assert.AreEqual(item.ExpectedTarget, item.Text.Substring(start, length), item.Text);
                }
                else
                {
                    Assert.IsFalse(diagnostics.Any(d => d.GetProperty("code").GetString() is
                        "productive_attribute_agreement_mismatch" or
                        "productive_morphology_agreement_mismatch" or
                        "productive_predicative_agreement_mismatch" or
                        "auxiliary_participle_agreement_mismatch" or
                        "quantified_noun_form_mismatch" or
                        "personal_numeral_selection_mismatch" or
                        "full_article_expected_for_subject_candidate"), item.Text);
                }
            }
        });
    }
}
