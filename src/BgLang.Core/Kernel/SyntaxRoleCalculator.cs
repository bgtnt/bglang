// Five basic role routes and nine explicit optional source groups.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using BgLang.Contracts;

namespace BgLang.Core;

internal static class SyntaxRoleCalculator
{
    // Syntax rule categories; current-to-syntax mapping below is an explicit prospective contract.
    internal enum SourcePos { Other, Noun, Adjective, Numeral, ProperNoun, Pronoun, Verb, Adverb, Particle, Preposition, Conjunction }
    internal enum Role { Predicate, Subject, Object, Complement, PrepositionalObject, Attribute, Adverbial, Possessive, ReflexiveClitic }
    internal enum Basis { ExactCategory, SurfaceRule, WeakTitleCase, CompleteUnknown, TypedFeatures, LicensedGraphMorphology }
    internal enum Route { SourceScan, Selected, ClosedThirdPersonMismatchPreview, Abstained, ProductiveGraph, ProductiveGraphPreview, ProductiveGraphMismatch }
    internal enum Status { Calculated, IncompleteInventory, UnsupportedSelectedPredicate }
    internal enum Rule
    {
        BasicPredicate, BasicSubject, ShortMasculineObject, BasicObject, BasicComplement,
        BasicPrepositionalObject, UnknownAttributeShape, RegisterTitle, NominalPossessive,
        FutureClitic, DaClitic, ReflexiveClitic, ImmediateClitic, ImperativeObjectClitic, ImpersonalDoshya,
        DaSubpredicate, PostverbalChaka, DativeSpeech,
        Zadneshkom, KrivoLyavo, KadeKade, Directional, Zamalko, ProductiveGraphPredicate, ProductiveGraphSubject,
        ProductiveNominalPhrasePredicate, ProductiveNominalPhraseSubject, ProductiveNominalPhraseAttribute,
        CoordinatedPredicate, BoundReflexiveClitic
    }
    // Projection is created once from the same immutable row by the shared adapter.
    // CanonicalLemma uses the existing lookup normalizer; this calculator never normalizes.
    internal sealed record Projection(SourcePos Pos, MorphologicalFeatures Features, string CanonicalLemma);
    internal sealed record Word(int TokenIndex, int Start, int Length, string Canonical,
        ImmutableArray<WordReading> Readings, ImmutableArray<Projection> Projection, bool Complete)
    {
        internal ImmutableArray<string> GraphTags { get; init; } = [];
        internal bool UsesGraph => !GraphTags.IsDefaultOrEmpty;
    }
    internal sealed record Support(int TokenIndex, ImmutableArray<int> ReadingIndices, Basis Basis);
    internal sealed record CopularBinding(
        int PredicateWordIndex,
        ImmutableArray<int> CarrierReadingIndices,
        int SubjectFirstWordIndex,
        int SubjectHeadWordIndex,
        ImmutableArray<int> SubjectReadingIndices,
        int PredicativeWordIndex,
        ImmutableArray<int> PredicativeReadingIndices)
    {
        internal ImmutableArray<Support> SubjectMembers { get; init; } = [];
        internal ImmutableArray<Support> SubjectMarkers { get; init; } = [];
    }
    internal sealed record Resolution(Route Route, int PredicateWordIndex, ImmutableArray<Support> Provenance)
    {
        internal IReadOnlyList<ContextOverlayRoleSelection> SelectedRoles { get; init; } = [];
        internal int GraphSubjectWordIndex { get; init; } = -1;
        internal int FusionPredicateWordIndex { get; init; } = -1;
        internal int FusionSubjectFirstWordIndex { get; init; } = -1;
        internal int FusionSubjectWordIndex { get; init; } = -1;
        internal CopularBinding? Copular { get; init; }
        internal int CopularPostposedSubjectFirstWordIndex { get; init; } = -1;
        internal IReadOnlyList<VerbalComplex> CoordinatedPredicates { get; init; } = [];
        internal CliticCluster? ImperativeClitics { get; init; }
        internal bool SuppressSourceScanSubject { get; init; }
        internal (int PredicateWordIndex, int SubjectWordIndex)? SourceScanSubjectExclusion { get; init; }
        internal (int PredicateTokenIndex, ContextOverlayRoleSelection Subject)? SubjectAfterGovernedPrefix { get; init; }
        internal IReadOnlyList<(int Preposition, int Head)> SpecifiedPrepositionalPhrases { get; init; } = [];
    }
    internal sealed record Candidate(Role Role, Rule Rule, int Start, int Length,
        ImmutableArray<Support> Targets, ImmutableArray<Support> Context);
    internal sealed record Result(Status Status, ImmutableArray<Word> OriginalWords,
        ImmutableArray<Candidate> Candidates, Resolution Resolution);

    // Bind once in the shared adapter; no raw-tag parser and no ProperNoun-to-Noun collapse.
    // This explicit current mapping is not a claim of archive upstream equivalence.
    internal static SourcePos FromCurrentCategory(MorphologicalPartOfSpeech pos) => pos switch
    {
        MorphologicalPartOfSpeech.Noun => SourcePos.Noun,
        MorphologicalPartOfSpeech.Adjective => SourcePos.Adjective,
        MorphologicalPartOfSpeech.Numeral => SourcePos.Numeral,
        MorphologicalPartOfSpeech.ProperNoun => SourcePos.ProperNoun,
        MorphologicalPartOfSpeech.PersonalPronoun or MorphologicalPartOfSpeech.Pronoun => SourcePos.Pronoun,
        MorphologicalPartOfSpeech.Verb => SourcePos.Verb,
        MorphologicalPartOfSpeech.Adverb => SourcePos.Adverb,
        MorphologicalPartOfSpeech.Particle => SourcePos.Particle,
        MorphologicalPartOfSpeech.Preposition => SourcePos.Preposition,
        MorphologicalPartOfSpeech.Conjunction => SourcePos.Conjunction,
        _ => SourcePos.Other
    };

    // One opt-in switch mirrors the source option; it controls all nine named groups.
    internal static Result Calculate(string text, int sentenceStart, int sentenceLength,
        ImmutableArray<Word> words, bool includeContextualHints, Resolution resolution,
        CancellationToken cancellationToken = default, SentenceClauseMap? clauseMap = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(resolution);
        cancellationToken.ThrowIfCancellationRequested();
        if (words.IsDefault || sentenceStart < 0 || sentenceLength < 0 ||
            sentenceLength > text.Length || sentenceStart > text.Length - sentenceLength)
            throw new ArgumentException("Invalid sentence or immutable inventory.");
        var tokenIds = new HashSet<int>();
        int previousEnd = sentenceStart;
        bool complete = true;
        foreach (Word word in words)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (word is null || word.TokenIndex < 0 || !tokenIds.Add(word.TokenIndex) ||
                word.Start < previousEnd || word.Length <= 0 || word.Length > sentenceLength ||
                word.Start - sentenceStart > sentenceLength - word.Length ||
                word.Readings.IsDefault || word.Projection.IsDefault ||
                (word.UsesGraph ? word.GraphTags.Length : word.Readings.Length) != word.Projection.Length || word.Canonical is null)
                throw new ArgumentException("Invalid original token/projection binding.");
            previousEnd = word.Start + word.Length;
            complete &= word.Complete;
            for (int j = 0; j < word.Projection.Length; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!word.UsesGraph && word.Readings[j] is null || word.Projection[j] is null ||
                    word.Projection[j].CanonicalLemma is null ||
                    !StringComparer.Ordinal.Equals(word.UsesGraph ? word.GraphTags[j] : word.Readings[j].PartOfSpeech, word.Projection[j].Features.RawTag))
                    throw new ArgumentException("Projection must retain the exact row's raw tag.");
            }
        }
        ValidateReferences(resolution.Provenance);
        if ((resolution.Route is Route.Selected or Route.ClosedThirdPersonMismatchPreview) &&
            !Valid(resolution.PredicateWordIndex))
            throw new ArgumentException("Selected predicate is outside this sentence.");
        if (!complete)
            return new(Status.IncompleteInventory, words, [], resolution);
        if (resolution.Route is Route.ProductiveGraph or Route.ProductiveGraphPreview or Route.ProductiveGraphMismatch)
        {
            if (words.Length > 2) return ProductiveNominal();
            if (words.Length != 2 || !words.Any(word => word.UsesGraph) || resolution.PredicateWordIndex != 1)
                throw new ArgumentException("Unsupported graph subject/predicate topology.");
            Support[] graphPredicate = resolution.Provenance.Where(s => s.TokenIndex == words[1].TokenIndex).ToArray();
            Support[] graphSubject = resolution.Provenance.Where(s => s.TokenIndex == words[0].TokenIndex).ToArray();
            if (graphPredicate.Length != 1 || graphSubject.Length != 1 || graphPredicate[0].ReadingIndices.Length == 0 || graphSubject[0].ReadingIndices.Length == 0)
                throw new ArgumentException("Graph topology needs both bound morphology supports.");
            return new(Status.Calculated, words,
            [
                new(Role.Predicate, Rule.ProductiveGraphPredicate, words[1].Start, words[1].Length, [graphPredicate[0]], [graphSubject[0]]),
                new(Role.Subject, Rule.ProductiveGraphSubject, words[0].Start, words[0].Length, [graphSubject[0]], [graphPredicate[0]])
            ], resolution);
        }
        if (words.Any(word => word.UsesGraph)) throw new ArgumentException("Graph morphology requires its bounded explicit route.");
        var output = ImmutableArray.CreateBuilder<Candidate>();
        bool opt = includeContextualHints;
        var imperative = resolution.ImperativeClitics;

        // Source order: possessive/title evidence does not require a predicate.
        if (opt)
        {
            for (int i = 1; i < words.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (clauseMap?.Slots[i].RequestVerbWordIndex is not >= 0 &&
                    resolution.Copular?.SubjectMarkers.Any(s => s.TokenIndex == words[i].TokenIndex) != true &&
                    NominalPossessiveAt(i) && Nominal(i - 1) && Bridge(i - 1, i) &&
                    !(imperative is { } cluster && (cluster.FirstWordIndex <= i && i <= cluster.LastWordIndex ||
                        i == resolution.FusionSubjectWordIndex)))
                    Emit(Role.Possessive, Rule.NominalPossessive, i, i,
                        [imperative.HasValue ? PossessiveSupport(i) : Surface(i)], [NominalRef(i - 1)]);
            }
            for (int i = 0; i + 2 < words.Length; i++)
            {
                if (C(i) == "на" && Has(i, SourcePos.Preposition) && C(i + 1) == "чорбаджи" &&
                    C(i + 2) == "сейрекоолу" && Unknown(i + 2) && StrongTitle(i + 2) && Chain(i, i + 2))
                {
                    Emit(Role.Attribute, Rule.RegisterTitle, i + 1, i + 1,
                        [Surface(i + 1)], [Ref(i, SourcePos.Preposition), UnknownRef(i + 2)]);
                    Emit(Role.PrepositionalObject, Rule.RegisterTitle, i, i + 2,
                        [Ref(i, SourcePos.Preposition), Surface(i + 1), UnknownRef(i + 2)], []);
                }
            }
        }

        int predicate = -1;
        bool isSelected = resolution.Route == Route.Selected;
        if (isSelected)
        {
            predicate = resolution.PredicateWordIndex;
        }
        else if (resolution.Route == Route.ClosedThirdPersonMismatchPreview)
        {
            predicate = resolution.PredicateWordIndex;
            if (!Predicate(predicate) && !Impersonal(predicate))
                return new(Status.UnsupportedSelectedPredicate, words, output.ToImmutable(), resolution);
        }
        else if (resolution.Route == Route.SourceScan)
        {
            if (resolution.Copular is { } copPred)
            {
                predicate = Valid(copPred.PredicateWordIndex) && !copPred.CarrierReadingIndices.IsEmpty
                    ? copPred.PredicateWordIndex : -1;
            }
            else if (Valid(resolution.FusionPredicateWordIndex) &&
                (Predicate(resolution.FusionPredicateWordIndex) || Impersonal(resolution.FusionPredicateWordIndex)))
            {
                predicate = resolution.FusionPredicateWordIndex;
            }
            else
            {
                for (int i = 0; i < words.Length; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    // Source excludes a homographic short clitic before a known predicate.
                    if (opt && i > 0 && C(i - 1) == "да" && DaShort(C(i)) &&
                        Predicate(i + 1) && Chain(i - 1, i + 1)) continue;
                    if (Predicate(i) || Impersonal(i)) { predicate = i; break; }
                }
            }
        }
        // Supplied abstention never silently falls back to first-VERB scanning.
        if (predicate < 0) return new(Status.Calculated, words, output.ToImmutable(), resolution);
        int p = predicate;
        // A matrix clause can resume after a relative clause. Its word indices retain that gap.
        int[]? predicateClauseWords = clauseMap?.Clauses is { Count: > 1 } clauses
            ? clauses.FirstOrDefault(c => Array.BinarySearch(c.WordIndices, p) >= 0)?.WordIndices ?? []
            : null;
        bool InPredicateClause(int index) =>
            predicateClauseWords is null || Array.BinarySearch(predicateClauseWords, index) >= 0;
        Support? selectedPredicate = null;
        if (isSelected)
        {
            foreach (var role in resolution.SelectedRoles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (role.Role != ContextOverlayRole.Predicate) continue;
                if (selectedPredicate is not null)
                    throw new ArgumentException("Selected relation has multiple predicates.");
                selectedPredicate = SelectedSupport(role, p);
            }
            if (selectedPredicate is null)
                throw new ArgumentException("Selected relation needs a bound predicate.");
        }
        Support predicateSupport = selectedPredicate ??
            (resolution.Copular is { } copCarrier && copCarrier.PredicateWordIndex == p && !copCarrier.CarrierReadingIndices.IsEmpty
                ? new(words[p].TokenIndex, copCarrier.CarrierReadingIndices, Basis.TypedFeatures)
                : PredicateRef(p));
        ImmutableArray<Support> predicateContext = resolution.Provenance;
        if (Impersonal(p)) predicateContext = predicateContext.AddRange(ImpersonalContext(p));
        Emit(Role.Predicate, Impersonal(p) ? Rule.ImpersonalDoshya : Rule.BasicPredicate,
            p, p, [predicateSupport], predicateContext);

        // Closed speech/da subordinate routes: no generic subordinate parser.
        if (opt && Chain(p, p + 4) && C(p) == "казах" && Predicate(p) &&
            C(p + 1) == "ти" && Has(p + 1, SourcePos.Pronoun) &&
            C(p + 2) == "да" && Has(p + 2, SourcePos.Particle) &&
            C(p + 3) == "се" && Has(p + 3, SourcePos.Particle) &&
            C(p + 4) == "погрижиш" && Predicate(p + 4))
            Emit(Role.Predicate, Rule.DativeSpeech, p + 4, p + 4, [PredicateRef(p + 4)],
                [predicateSupport, Ref(p + 1, SourcePos.Pronoun), Ref(p + 2, SourcePos.Particle), Ref(p + 3, SourcePos.Particle)]);
        if (opt && Chain(p, p + 3) && C(p + 1) == "да" && Has(p + 1, SourcePos.Particle) &&
            DaShort(C(p + 2)) && Has(p + 2, SourcePos.Pronoun) && Predicate(p) && Predicate(p + 3) &&
            DaTriple(C(p), C(p + 2), C(p + 3)))
        {
            Emit(Role.Object, Rule.DaSubpredicate, p + 2, p + 2, [Ref(p + 2, SourcePos.Pronoun)],
                [predicateSupport, Ref(p + 1, SourcePos.Particle), PredicateRef(p + 3)]);
            Emit(Role.Predicate, Rule.DaSubpredicate, p + 3, p + 3, [PredicateRef(p + 3)],
                [predicateSupport, Ref(p + 1, SourcePos.Particle), Ref(p + 2, SourcePos.Pronoun)]);
        }
        if (opt)
            for (int i = 0; i < p && i + 1 < words.Length; i++)
                if (Unknown(i) && Has(i + 1, SourcePos.Noun) && AttributeShape(C(i), cancellationToken) && Bridge(i, i + 1))
                    Emit(Role.Attribute, Rule.UnknownAttributeShape, i, i, [UnknownRef(i)],
                        [Ref(i + 1, SourcePos.Noun), predicateSupport]);

        bool subjectBefore = false;
        bool postNominalHandled = false;
        var prefix = resolution.SubjectAfterGovernedPrefix;
        int prefixHead = prefix is { } witness && witness.PredicateTokenIndex == words[p].TokenIndex
            ? WordIndex(witness.Subject.TokenIndex) : -1;
        if (isSelected)
        {
            bool subjectEmitted = false;
            foreach (var role in resolution.SelectedRoles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (role.Role != ContextOverlayRole.Subject) continue;
                int head = WordIndex(role.TokenIndex);
                if (head == p) throw new ArgumentException("Selected predicate cannot also be a subject.");
                Support target = SelectedSupport(role, head);
                // Fusion owns the phrase extent; only the selected head owns reading support.
                int first = resolution.FusionSubjectFirstWordIndex;
                if (resolution.FusionPredicateWordIndex != p || resolution.FusionSubjectWordIndex != head ||
                    !Valid(first) || first > head || first <= p && p < head)
                    first = head;
                var copular = resolution.Copular;
                bool ownedNominal = copular?.SubjectHeadWordIndex == head && !copular.SubjectMembers.IsEmpty;
                Emit(Role.Subject, Rule.BasicSubject, first, head, ownedNominal ? copular!.SubjectMembers : [target],
                    (head < p && Chain(head, p) ? BoundaryContext(head, p, predicateSupport) : ImmutableArray.Create(predicateSupport))
                        .AddRange(ownedNominal ? copular!.SubjectMarkers : []));
                subjectBefore |= head < p;
                postNominalHandled |= first > p;
                subjectEmitted = true;
            }
            if (!subjectEmitted && opt && Valid(resolution.FusionSubjectWordIndex) &&
                resolution.FusionSubjectWordIndex != p)
            {
                int end = resolution.FusionSubjectWordIndex;
                int first = Valid(resolution.FusionSubjectFirstWordIndex) && resolution.FusionSubjectFirstWordIndex <= end
                    ? resolution.FusionSubjectFirstWordIndex : end;
                var targets = ImmutableArray.CreateBuilder<Support>();
                for (int i = first; i <= end; i++)
                    targets.Add(words[i].Projection.Length == 0 && !WeakTitle(i) ? Surface(i) : NominalRef(i));
                Emit(Role.Subject, Rule.BasicSubject, first, end, targets.ToImmutable(),
                    end < p && Chain(end, p) ? BoundaryContext(end, p, predicateSupport) : [predicateSupport]);
                subjectBefore = end < p;
                postNominalHandled = first > p;
            }
        }
        else if (resolution.Route == Route.SourceScan && resolution.Copular is { } copSubj)
        {
            if (copSubj.PredicateWordIndex == p && Valid(copSubj.SubjectHeadWordIndex) &&
                copSubj.SubjectHeadWordIndex != p && !copSubj.SubjectReadingIndices.IsEmpty)
            {
                int head = copSubj.SubjectHeadWordIndex;
                int first = Valid(copSubj.SubjectFirstWordIndex) && copSubj.SubjectFirstWordIndex <= head &&
                    !(copSubj.SubjectFirstWordIndex <= p && p < head)
                    ? copSubj.SubjectFirstWordIndex : head;
                var targets = ImmutableArray.CreateBuilder<Support>(head - first + 1);
                if (!copSubj.SubjectMembers.IsEmpty) targets.AddRange(copSubj.SubjectMembers);
                else
                {
                    for (int i = first; i < head; i++)
                        targets.Add(words[i].Projection.Length == 0 && !WeakTitle(i) ? Surface(i) : NominalRef(i));
                    targets.Add(new(words[head].TokenIndex, copSubj.SubjectReadingIndices, Basis.TypedFeatures));
                }
                Emit(Role.Subject, Rule.BasicSubject, first, head, targets.ToImmutable(),
                    (head < p && Chain(head, p) ? BoundaryContext(head, p, predicateSupport) : ImmutableArray.Create(predicateSupport))
                        .AddRange(copSubj.SubjectMarkers));
                subjectBefore = head < p;
                postNominalHandled = first > p;
            }
        }
        else if (resolution.Route == Route.SourceScan && prefix is { } local &&
            prefixHead >= 0 && prefixHead < p && InPredicateClause(prefixHead) && Chain(prefixHead, p))
        {
            // Local evidence supplies a candidate even when Fusion abstains from subject inference.
            Emit(Role.Subject, Rule.BasicSubject, prefixHead, prefixHead, [SelectedSupport(local.Subject, prefixHead)],
                BoundaryContext(prefixHead, p, predicateSupport));
            subjectBefore = true;
        }
        else if (resolution.Route == Route.SourceScan && Valid(resolution.FusionSubjectWordIndex) &&
            resolution.FusionSubjectWordIndex != p)
        {
            int end = resolution.FusionSubjectWordIndex;
            int first = Valid(resolution.FusionSubjectFirstWordIndex) && resolution.FusionSubjectFirstWordIndex <= end
                ? resolution.FusionSubjectFirstWordIndex : end;
            var targets = ImmutableArray.CreateBuilder<Support>();
            for (int i = first; i <= end; i++)
                targets.Add(words[i].Projection.Length == 0 && !WeakTitle(i) ? Surface(i) : NominalRef(i));
            Emit(Role.Subject, Rule.BasicSubject, first, end, targets.ToImmutable(),
                end < p && Chain(end, p) ? BoundaryContext(end, p, predicateSupport) : [predicateSupport]);
            subjectBefore = end < p;
            postNominalHandled = first > p;
        }
        else if (!resolution.SuppressSourceScanSubject)
        {
            int end = p - 1;
            if (FutureCluster(p) || DaCluster(p) || Impersonal(p) || NeuterFrame(p)) end = p - 3;
            else if (Reflexive(p) || Immediate(p) || (opt && C(p - 1) == "не" && Bridge(p - 1, p))) end = p - 2;
            else if ((C(p - 1) == "ще" && Has(p - 1, SourcePos.Particle)) || Has(p - 1, SourcePos.Adverb)) end = p - 2;
            while (end >= 0 && Preposition(C(end))) end--;
            if (end >= 0 && Nominal(end) && Chain(end, p) && SpecifiedPhraseAt(end) is null &&
                !(resolution.SourceScanSubjectExclusion is { } excluded &&
                  excluded.PredicateWordIndex == p && excluded.SubjectWordIndex == end))
            {
                int first = end;
                while (first > 0 && Nominal(first - 1) && !Has(first - 1, SourcePos.Preposition) &&
                    SpecifiedPhraseAt(first - 1) is null && Bridge(first - 1, first)) first--;
                if (first == 0 || !Has(first - 1, SourcePos.Preposition) || !Bridge(first - 1, first))
                {
                    var modifiers = ShortMasculineRefs(first, end);
                    bool divert = modifiers.Length > 0 && FirstOrSecondPredicate(p) && !FirstOrSecondPronoun(first, end);
                    ImmutableArray<Support> nominal = NominalRefs(first, end);
                    Emit(divert ? Role.Object : Role.Subject, divert ? Rule.ShortMasculineObject : Rule.BasicSubject,
                        first, end, nominal, BoundaryContext(end, p, predicateSupport).AddRange(modifiers));
                    subjectBefore = !divert;
                }
            }
        }

        // The closed neuter frame suppresses se; the closed impersonal emits BOTH objects.
        int requestObject = -1;
        if (opt && clauseMap is not null && C(p) == "моля")
        {
            for (int i = Math.Max(0, p - 2); i <= Math.Min(words.Length - 1, p + 1); i++)
            {
                WordSlot slot = clauseMap.Slots[i];
                if (slot.RequestVerbWordIndex != p || !InPredicateClause(i)) continue;
                requestObject = i;
                Emit(Role.Object, Rule.ImmediateClitic, i, i,
                    [new(words[i].TokenIndex, slot.Active.ToImmutableArray(), Basis.TypedFeatures)], [predicateSupport]);
            }
        }
        HashSet<int>? verbalObjectStarts = null;
        var chain = resolution.CoordinatedPredicates;
        bool coordinated = opt && chain.Count > 1 && chain[0].FiniteCarrierWordIndex == p &&
            resolution.Route != Route.ClosedThirdPersonMismatchPreview;
        if (coordinated)
        {
            Support primaryCarrier = CarrierSupport(chain[0]);
            foreach (VerbalComplex verb in chain)
            {
                int carrier = verb.FiniteCarrierWordIndex;
                Support support = CarrierSupport(verb);
                if (carrier != p)
                {
                    int connector = clauseMap!.Clauses[verb.ClauseId].WordIndices[0];
                    Support marker = Ref(connector, SourcePos.Conjunction);
                    Emit(Role.Predicate, Rule.CoordinatedPredicate, carrier, carrier, [support],
                        marker.ReadingIndices.IsEmpty ? [primaryCarrier] : [primaryCarrier, marker]);
                }
                CliticCluster clitics = verb.CarrierClitics();
                EmitObjectClitics(clitics, support, verb.IsImperativeCarrier ? Rule.ImperativeObjectClitic : Rule.ImmediateClitic);
                int reflexive = clitics.ReflexiveWordIndex;
                if (clitics.HasReflexiveSe && C(reflexive) == "се")
                {
                    var rows = Indices(reflexive, row => row.Pos == SourcePos.Particle);
                    if (!rows.IsEmpty)
                        Emit(Role.ReflexiveClitic, Rule.BoundReflexiveClitic, reflexive, reflexive,
                            [new(words[reflexive].TokenIndex, rows, Basis.TypedFeatures)], [support]);
                }
            }
            if (verbalObjectStarts is not null)
                output.RemoveAll(c => c.Role == Role.Possessive && verbalObjectStarts.Contains(c.Start));
        }
        else if (imperative is { } bound)
            EmitObjectClitics(bound, predicateSupport, Rule.ImperativeObjectClitic);
        else if (opt && requestObject < 0 && !NeuterFrame(p))
        {
            if (Impersonal(p))
            {
                Emit(Role.Object, Rule.ImpersonalDoshya, p - 2, p - 2, [Ref(p - 2, SourcePos.Pronoun)], ImpersonalContext(p));
                Emit(Role.Object, Rule.ImpersonalDoshya, p - 1, p - 1, [Ref(p - 1, SourcePos.Particle, SourcePos.Pronoun)], ImpersonalContext(p));
            }
            else if (FutureCluster(p) || DaCluster(p) || Reflexive(p) || Immediate(p))
            {
                Rule rule = FutureCluster(p) ? Rule.FutureClitic : DaCluster(p) ? Rule.DaClitic :
                    Reflexive(p) ? Rule.ReflexiveClitic : Rule.ImmediateClitic;
                var context = ImmutableArray.CreateBuilder<Support>();
                context.Add(predicateSupport);
                if (FutureCluster(p) || DaCluster(p)) context.Add(Surface(p - 2));
                else if (C(p - 1) == "те") context.Add(C(p - 2) == "да" ?
                    Ref(p - 2, SourcePos.Particle) : Ref(p - 2, SourcePos.Noun, SourcePos.Pronoun));
                Emit(Role.Object, rule, p - 1, p - 1, [Surface(p - 1)], context.ToImmutable());
            }
        }
        if (opt && !subjectBefore && (isSelected || !postNominalHandled) && p == 0 &&
            C(p) == "чака" && C(p + 1) == "ни" && Valid(p + 2) && !Preposition(C(p + 2)) &&
            InPredicateClause(p + 1) && InPredicateClause(p + 2) && Nominal(p + 2) && Chain(p, p + 2))
        {
            int last = ExtendNominal(p + 2);
            // Keep the clitic rule independent of main subject selection, but do not widen a selected head.
            ImmutableArray<Support> nominal = isSelected && postNominalHandled
                ? output.Where(c => c.Role == Role.Subject && c.Start >= words[p + 2].Start &&
                    c.Start + c.Length <= words[last].Start + words[last].Length)
                    .SelectMany(c => c.Targets).ToImmutableArray()
                : NominalRefs(p + 2, last);
            if (!nominal.IsEmpty)
            {
                Emit(Role.Object, Rule.PostverbalChaka, p + 1, p + 1, [Surface(p + 1)],
                    ImmutableArray.Create(predicateSupport).AddRange(nominal));
                if (!isSelected)
                    Emit(Role.Subject, Rule.PostverbalChaka, p + 2, last, nominal, [predicateSupport, Surface(p + 1)]);
                postNominalHandled = true;
            }
        }
        if (resolution.Copular is { } ownedSubject)
            foreach (Support marker in ownedSubject.SubjectMarkers)
            {
                int at = WordIndex(marker.TokenIndex);
                if (Valid(at) && marker.ReadingIndices.All(r => words[at].Projection[r].Features is
                    { PartOfSpeech: MorphologicalPartOfSpeech.Pronoun, IsShortForm: true }))
                    Emit(Role.Possessive, Rule.NominalPossessive, at, at, [marker],
                        [new(words[ownedSubject.SubjectHeadWordIndex].TokenIndex, ownedSubject.SubjectReadingIndices, Basis.TypedFeatures)]);
            }
        int objectStart = Math.Max(p, imperative?.LastWordIndex ?? -1) + 1;
        if (imperative.HasValue && postNominalHandled && resolution.FusionSubjectWordIndex == objectStart)
        {
            objectStart++;
            postNominalHandled = false;
        }
        if (resolution.Copular is { } copComplement && copComplement.PredicateWordIndex == p)
        {
            if (Valid(copComplement.PredicativeWordIndex) && !copComplement.PredicativeReadingIndices.IsEmpty)
            {
                int predIdx = copComplement.PredicativeWordIndex;
                Emit(Role.Complement, Rule.BasicComplement, predIdx, predIdx,
                    [new(words[predIdx].TokenIndex, copComplement.PredicativeReadingIndices, Basis.TypedFeatures)],
                    [predicateSupport]);
            }
            postNominalHandled = true;
        }
        else if (resolution.CopularPostposedSubjectFirstWordIndex > p)
        {
            postNominalHandled = true;
        }
        if (!postNominalHandled)
        {
            bool copula = Copula(C(p)) || !predicateSupport.ReadingIndices.IsEmpty &&
                predicateSupport.ReadingIndices.All(r => TextPredicateLinkAnalyzer.CopularLemma(words[p].Projection[r].CanonicalLemma));
            int first = AfterFocusQualifiers(objectStart);
            if (first != requestObject && Joined(first) && !Coordinator(first) && !Preposition(C(first)) && Nominal(first) &&
                !(imperative.HasValue && BulgarianFunctionWords.TryGetPersonalSubjectPronoun(C(first), out _)))
            {
                var targets = ImmutableArray.CreateBuilder<Support>();
                int last = ExtendNominal(first, targets);
                if (copula || !FullMasculineNominal(first, last) &&
                    (first == p + 1 || !words[p].Projection.All(row =>
                        row.Features.DeclaredTransitivity == MorphologicalVerbTransitivity.Intransitive)) &&
                    (resolution.Route != Route.SourceScan || subjectBefore || !PossiblePostposedSubject(last)))
                    Emit(copula ? Role.Complement : Role.Object, copula ? Rule.BasicComplement : Rule.BasicObject,
                        first, last, targets.ToImmutable(), [predicateSupport]);
            }
        }
        if (opt) AddAdverbials(p, predicateSupport);
        for (int i = p + 1; i + 1 < words.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Preposition(C(i)) || !InPredicateClause(i) || !InPredicateClause(i + 1) || !Bridge(i, i + 1)) continue;
            int last;
            if (SpecifiedPhraseAt(i) is { } phrase && phrase.Preposition == i && InPredicateClause(phrase.Head) && Chain(i, phrase.Head))
                last = phrase.Head;
            else if (Nominal(i + 1)) last = ExtendNominal(i + 1);
            else continue;
            var targets = ImmutableArray.CreateBuilder<Support>();
            targets.Add(Ref(i, SourcePos.Preposition));
            for (int j = i + 1; j <= last; j++)
                targets.Add(Nominal(j) ? NominalRef(j) : Ref(j, SourcePos.Adverb));
            Emit(Role.PrepositionalObject, Rule.BasicPrepositionalObject, i, last, targets.ToImmutable(), [predicateSupport]);
            break;
        }
        return new(Status.Calculated, words, output.ToImmutable(), resolution);

        bool Valid(int i) => i >= 0 && i < words.Length;
        (int Preposition, int Head)? SpecifiedPhraseAt(int i)
        {
            foreach (var phrase in resolution.SpecifiedPrepositionalPhrases)
                if (phrase.Preposition <= i && i <= phrase.Head) return phrase;
            return null;
        }
        string C(int i) => Valid(i) ? words[i].Canonical : "";
        bool Unknown(int i) => Valid(i) && words[i].Readings.Length == 0;
        bool Has(int i, params SourcePos[] kinds)
        {
            if (!Valid(i)) return false;
            foreach (Projection projection in words[i].Projection)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Array.IndexOf(kinds, projection.Pos) >= 0) return true;
            }
            return false;
        }
        ImmutableArray<int> Indices(int i, Func<Projection, bool> accepts)
        {
            var indices = ImmutableArray.CreateBuilder<int>();
            if (Valid(i)) for (int j = 0; j < words[i].Projection.Length; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (accepts(words[i].Projection[j])) indices.Add(j);
            }
            return indices.ToImmutable();
        }
        Support Ref(int i, params SourcePos[] kinds)
        {
            var indices = Indices(i, x => Array.IndexOf(kinds, x.Pos) >= 0);
            return new(words[i].TokenIndex, indices, indices.Length > 0 ? Basis.ExactCategory : Basis.SurfaceRule);
        }
        Support Surface(int i) => new(words[i].TokenIndex, [], Basis.SurfaceRule);
        Support CarrierSupport(VerbalComplex verb) => new(words[verb.FiniteCarrierWordIndex].TokenIndex,
            verb.CarrierFiniteReadings.ToImmutableArray(), Basis.TypedFeatures);

        void EmitObjectClitics(CliticCluster bound, Support carrier, Rule rule)
        {
            int dative = bound.DativeCliticWordIndex;
            if (Valid(dative))
                ObjectClitic(dative, Indices(dative, row => row.Features is
                    { PartOfSpeech: MorphologicalPartOfSpeech.PersonalPronoun, Case: MorphologicalCase.Dative,
                      IsShortForm: true, HasConflictingFeatures: false, HasUnrecognizedFeatures: false }));
            if (Valid(bound.AccusativeCliticWordIndex))
                ObjectClitic(bound.AccusativeCliticWordIndex, bound.AccusativeCliticReadings.ToImmutableArray());

            void ObjectClitic(int i, ImmutableArray<int> readings)
            {
                if (readings.IsEmpty || i == requestObject || (!coordinated && !InPredicateClause(i))) return;
                if (resolution.Copular?.SubjectMarkers.Any(s => s.TokenIndex == words[i].TokenIndex) == true) return;
                if (coordinated)
                {
                    // A preceding noun can host a possessive clitic («моливът ми е тук»).
                    if (i > 0 && carrier.TokenIndex != words[i - 1].TokenIndex && Bridge(i - 1, i) &&
                        Has(i - 1, SourcePos.Noun, SourcePos.ProperNoun) && NominalPossessiveAt(i)) return;
                    (verbalObjectStarts ??= []).Add(words[i].Start);
                }
                Emit(Role.Object, rule, i, i, [new(words[i].TokenIndex, readings, Basis.TypedFeatures)], [carrier]);
            }
        }

        bool NominalPossessiveAt(int i) => Possessive(C(i)) ||
            imperative.HasValue && Has(i - 1, SourcePos.Noun, SourcePos.ProperNoun) &&
            BulgarianFunctionWords.HasAny(C(i), FunctionWordClasses.PossessiveOrDativeClitic) &&
            !PossessiveSupport(i).ReadingIndices.IsEmpty;
        Support PossessiveSupport(int i)
        {
            var readings = Indices(i, row => row.Features is
                { PartOfSpeech: MorphologicalPartOfSpeech.Pronoun, IsShortForm: true, HasConflictingFeatures: false });
            return readings.IsEmpty ? Surface(i) : new(words[i].TokenIndex, readings, Basis.TypedFeatures);
        }
        Support UnknownRef(int i) => new(words[i].TokenIndex, [], Basis.CompleteUnknown);
        bool Predicate(int i) => Valid(i) && (Has(i, SourcePos.Verb) || Copula(C(i)));
        Support PredicateRef(int i) => Ref(i, SourcePos.Verb);
        bool Nominal(int i)
        {
            if (!Valid(i)) return false;
            if (Indices(i, x => IsNominal(x.Pos)).Length > 0) return true;
            if (!WeakTitle(i)) return false;
            foreach (WordReading reading in words[i].Readings)
                if (!string.IsNullOrWhiteSpace(reading.PartOfSpeech)) return false;
            return true;
        }
        Support NominalRef(int i)
        {
            var indices = Indices(i, x => IsNominal(x.Pos));
            return new(words[i].TokenIndex, indices, indices.Length > 0 ? Basis.ExactCategory : Basis.WeakTitleCase);
        }
        ImmutableArray<Support> NominalRefs(int first, int last)
        {
            var refs = ImmutableArray.CreateBuilder<Support>();
            for (int i = first; i <= last; i++) refs.Add(NominalRef(i));
            return refs.ToImmutable();
        }
        bool FullMasculineNominal(int first, int last)
        {
            for (int i = first; i <= last; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Indices(i, row => IsNominal(row.Pos) && !row.Features.HasConflictingFeatures &&
                    !row.Features.HasUnrecognizedFeatures && row.Features.Article == MorphologicalArticle.Full &&
                    row.Features.Gender == MorphologicalGender.Masculine &&
                    row.Features.Number == MorphologicalNumber.Singular).Length > 0) return true;
            }
            return false;
        }
        // This is an abstention guard, never authority for a Subject candidate.
        bool PossiblePostposedSubject(int head)
        {
            bool thirdSingular = false, thirdPlural = false;
            foreach (Projection predicateRow in words[p].Projection)
            {
                cancellationToken.ThrowIfCancellationRequested();
                MorphologicalFeatures f = predicateRow.Features;
                if (predicateRow.Pos != SourcePos.Verb || f.HasUnrecognizedFeatures ||
                    !ContextEvidenceGuards.IsPersonalPredicate(f)) return true;
                if (f.VerbForm != MorphologicalVerbForm.Finite || f.Person != MorphologicalPerson.Third) continue;
                thirdSingular |= f.Number == MorphologicalNumber.Singular;
                thirdPlural |= f.Number == MorphologicalNumber.Plural;
            }
            if (!thirdSingular && !thirdPlural) return false;
            if (words[head].Projection.Length == 0) return true;
            foreach (Projection nominalRow in words[head].Projection)
            {
                cancellationToken.ThrowIfCancellationRequested();
                MorphologicalFeatures f = nominalRow.Features;
                if (nominalRow.Pos == SourcePos.Pronoun && !f.HasConflictingFeatures &&
                    (f.Case is MorphologicalCase.Accusative or MorphologicalCase.Dative or MorphologicalCase.PrepositionalDative ||
                     f.IsShortForm is true)) continue;
                MorphologicalPerson? person = nominalRow.Pos is SourcePos.Noun or SourcePos.ProperNoun
                    ? MorphologicalPerson.Third : f.Person;
                if (nominalRow.Pos is not (SourcePos.Noun or SourcePos.ProperNoun or SourcePos.Pronoun) ||
                    f.HasUnrecognizedFeatures || f.HasConflictingFeatures || person is null ||
                    f.Number is not (MorphologicalNumber.Singular or MorphologicalNumber.Plural)) return true;
                if (thirdSingular && ContextEvidenceGuards.PersonNumberTupleMatches((person, f.Number),
                        (MorphologicalPerson.Third, MorphologicalNumber.Singular)) ||
                    thirdPlural && ContextEvidenceGuards.PersonNumberTupleMatches((person, f.Number),
                        (MorphologicalPerson.Third, MorphologicalNumber.Plural))) return true;
            }
            return false;
        }
        bool FocusQualifier(int i) => BulgarianFunctionWords.IsPostverbalFocusQualifier(C(i)) &&
            words[i].Projection.Any(row => row.Pos is SourcePos.Adverb or SourcePos.Particle &&
                !row.Features.HasConflictingFeatures && !row.Features.HasUnrecognizedFeatures);

        bool Joined(int i) => Bridge(i - 1, i) && InPredicateClause(i);
        bool Coordinator(int i) => C(i) is "и" or "или";

        int AfterFocusQualifiers(int i)
        {
            while (Joined(i) && FocusQualifier(i) && !CanModifyFollowingNoun(i))
            {
                bool coordinated = Joined(i + 1) && Coordinator(i + 1) && Joined(i + 2);
                if (coordinated && FocusQualifier(i + 2)) i++; // „само и единствено книгата“
                else if (Copula(C(p)) && Has(i, SourcePos.Adjective) &&
                    (!Joined(i + 1) || !Nominal(i + 1) || coordinated && Has(i + 2, SourcePos.Adjective)))
                    break; // „Детето е само“, „само и спокойно“.
                i++;
            }
            return i;
        }

        bool CanModifyFollowingNoun(int modifier)
        {
            foreach (Projection adjective in words[modifier].Projection)
            {
                if (adjective.Pos != SourcePos.Adjective || !ContextEvidenceGuards.HasNominalAxes(adjective.Features)) continue;
                for (int next = modifier + 1; Joined(next); next++)
                {
                    if (Coordinator(next) && Joined(next + 1) && Has(next + 1, SourcePos.Adjective)) next++;
                    var readings = words[next].Projection;
                    if (readings.Any(row => row.Features.Article == MorphologicalArticle.Indefinite &&
                        ContextEvidenceGuards.AttributeAgreement(adjective.Features, row.Features))) return true;
                    if (!readings.Any(row => row.Pos == SourcePos.Adjective &&
                        ContextEvidenceGuards.HasNominalAxes(row.Features) &&
                        row.Features.Article == MorphologicalArticle.Indefinite &&
                        ContextEvidenceGuards.NominalTupleMatches((adjective.Features.Number, adjective.Features.Gender),
                            (row.Features.Number, row.Features.Gender)))) break;
                }
            }
            return false;
        }

        int ExtendNominal(int first, ImmutableArray<Support>.Builder? postverbalTargets = null)
        {
            int last = first;
            while (true)
            {
                postverbalTargets?.Add(FocusQualifier(last) ? Ref(last, SourcePos.Adjective) : NominalRef(last));
                int next = last + 1;
                if (!Joined(next)) break;
                if (postverbalTargets is not null)
                {
                    if (imperative.HasValue && Has(last, SourcePos.Noun, SourcePos.ProperNoun) && NominalPossessiveAt(next)) break;
                    if (Coordinator(next) && Joined(next + 1) && (FocusQualifier(next + 1) || FocusQualifier(last)))
                        next++;
                    int member = AfterFocusQualifiers(next);
                    if (!Joined(member) || member > last + 1 && Coordinator(member)) break;
                    next = member;
                }
                if (Preposition(C(next)) || !Nominal(next)) break;
                if (clauseMap is not null &&
                    (postverbalTargets is not null && PredicativeGrammarEvidence.HasTemporalBoundary(text, clauseMap.Words, next, p, cancellationToken) ||
                     last > first && next == last + 1 && ContextEvidenceGuards.CanBeBareTemporalAdjunct(clauseMap.Words[next]) &&
                     char.IsLower(clauseMap.Words[next].Token.Text[0]) &&
                     clauseMap.Words[last] is { Complete: true, UsesGraph: false, Readings.Count: > 0 } noun &&
                     noun.Readings.All(r => r.Features.PartOfSpeech == MorphologicalPartOfSpeech.Noun &&
                         !ContextEvidenceGuards.IsTemporalOrMeasureLemma(r.Lemma)))) break;
                last = next;
            }
            return last;
        }
        // Original literal whitespace also bounds the basic nominal spans.
        bool Bridge(int a, int b)
        {
            if (!Valid(a) || b != a + 1 || !Valid(b)) return false;
            int start = words[a].Start + words[a].Length, stop = words[b].Start;
            if (start >= stop) return false;
            for (int k = start; k < stop; k++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!char.IsWhiteSpace(text[k])) return false;
            }
            return true;
        }
        bool Chain(int first, int last)
        {
            if (!Valid(first) || !Valid(last) || last < first) return false;
            for (int i = first; i < last; i++) if (!Bridge(i, i + 1)) return false;
            return true;
        }
        bool WeakTitle(int i)
        {
            Word w = words[i];
            if (!char.IsUpper(text[w.Start])) return false;
            for (int k = w.Start; k < w.Start + w.Length; k++) if (Cyrillic(text[k])) return true;
            return false;
        }
        bool StrongTitle(int i)
        {
            Word w = words[i];
            if (!Cyrillic(text[w.Start]) || !char.IsUpper(text[w.Start])) return false;
            for (int k = w.Start + 1; k < w.Start + w.Length; k++)
                if (!Cyrillic(text[k]) || !char.IsLower(text[k])) return false;
            return true;
        }
        bool FutureCluster(int i) => opt && Chain(i - 2, i) && C(i - 2) == "ще" && FutureClitic(C(i - 1));
        bool DaCluster(int i) => opt && Chain(i - 2, i) && C(i - 2) == "да" && DaShort(C(i - 1));
        bool Reflexive(int i) => opt && C(i - 1) == "се" && Bridge(i - 1, i);
        bool Immediate(int i) => opt && Bridge(i - 1, i) &&
            (C(i - 1) is "го" or "я" or "ги" or "ме" || C(i - 1) == "те" && Bridge(i - 2, i - 1) &&
             !(SpecifiedPhraseAt(i - 2) is not null && words[i].Projection.All(row =>
                 row.Features.DeclaredTransitivity == MorphologicalVerbTransitivity.Intransitive)) &&
             (C(i - 2) == "да" ? Has(i - 2, SourcePos.Particle) : Has(i - 2, SourcePos.Noun, SourcePos.Pronoun)));
        bool Impersonal(int i) => opt && Chain(i - 2, i + 1) && C(i) == "дощя" &&
            C(i - 2) == "ми" && C(i - 1) == "се" && C(i + 1) == "да" &&
            Has(i - 2, SourcePos.Pronoun) && Has(i - 1, SourcePos.Particle, SourcePos.Pronoun) && Has(i + 1, SourcePos.Particle);
        ImmutableArray<Support> ImpersonalContext(int i) => [Ref(i - 2, SourcePos.Pronoun),
            Ref(i - 1, SourcePos.Particle, SourcePos.Pronoun), Surface(i), Ref(i + 1, SourcePos.Particle)];
        bool NeuterFrame(int i) => opt && Chain(i - 4, i) && C(i - 4) == "и" && Has(i - 4, SourcePos.Conjunction) &&
            C(i - 3) == "то" && Has(i - 3, SourcePos.Pronoun) && C(i - 2) == "ще" && Has(i - 2, SourcePos.Particle) &&
            C(i - 1) == "се" && Has(i - 1, SourcePos.Particle) && C(i) == "превърне" && Predicate(i);
        ImmutableArray<Support> BoundaryContext(int endIndex, int i, Support mainPredicate)
        {
            var refs = ImmutableArray.CreateBuilder<Support>();
            refs.Add(mainPredicate);
            for (int k = endIndex + 1; k < i; k++) refs.Add(Surface(k));
            if (Impersonal(i)) refs.AddRange(ImpersonalContext(i));
            if (NeuterFrame(i))
            {
                refs.Add(Ref(i - 4, SourcePos.Conjunction)); refs.Add(Ref(i - 3, SourcePos.Pronoun));
                refs.Add(Ref(i - 2, SourcePos.Particle)); refs.Add(Ref(i - 1, SourcePos.Particle));
            }
            return refs.ToImmutable();
        }
        bool FirstOrSecondPredicate(int i)
        {
            string c = C(i);
            if (!(c.EndsWith("х", StringComparison.Ordinal) || c.EndsWith("хме", StringComparison.Ordinal) ||
                  c.EndsWith("хте", StringComparison.Ordinal) || c.EndsWith("ш", StringComparison.Ordinal))) return false;
            var indices = Indices(i, x => x.Pos == SourcePos.Verb);
            if (indices.Length == 0) return false;
            foreach (int j in indices)
            {
                var f = words[i].Projection[j].Features;
                if (f.HasConflictingFeatures || f.Person is not (MorphologicalPerson.First or MorphologicalPerson.Second) ||
                    f.VerbForm is not (MorphologicalVerbForm.Finite or MorphologicalVerbForm.Imperative)) return false;
            }
            return true;
        }
        bool FirstOrSecondPronoun(int first, int last)
        {
            for (int i = first; i <= last; i++)
                if (Indices(i, x => x.Pos == SourcePos.Pronoun && !x.Features.HasConflictingFeatures &&
                    (x.Features.Person is MorphologicalPerson.First or MorphologicalPerson.Second)).Length > 0) return true;
            return false;
        }
        ImmutableArray<Support> ShortMasculineRefs(int first, int last)
        {
            var refs = ImmutableArray.CreateBuilder<Support>();
            for (int i = first; i <= last; i++)
            {
                int wordIndex = i;
                var indices = Indices(i, x => !x.Features.HasConflictingFeatures &&
                    x.Features.Article == MorphologicalArticle.Short && x.Features.Gender == MorphologicalGender.Masculine &&
                    x.Features.Number == MorphologicalNumber.Singular &&
                    (x.Pos == SourcePos.Adjective && C(wordIndex).EndsWith("ия", StringComparison.Ordinal) ||
                     x.Pos == SourcePos.Noun && x.Features.RawTag?.StartsWith("Съществително:", StringComparison.OrdinalIgnoreCase) == true &&
                     x.CanonicalLemma.Length > 0 && C(wordIndex) == x.CanonicalLemma + "а"));
                if (indices.Length > 0) refs.Add(new(words[i].TokenIndex, indices, Basis.TypedFeatures));
            }
            return refs.ToImmutable();
        }
        void AddAdverbials(int i, Support mainPredicate)
        {
            for (int a = 0; a < words.Length; a++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Rule? rule = null;
                var context = ImmutableArray.CreateBuilder<Support>();
                context.Add(mainPredicate);
                if (a > i && C(a) == "заднешком" && Preposition(C(a + 1)) && Bridge(a, a + 1))
                { rule = Rule.Zadneshkom; context.Add(Ref(a + 1, SourcePos.Preposition)); }
                else if (a + 2 == i && C(a) == "криво-ляво" && C(a + 1) == "ще" && Predicate(i) && Chain(a, i))
                { rule = Rule.KrivoLyavo; context.Add(Surface(a + 1)); }
                else if (a == i + 1 && C(i) == "беше" && C(a) == "къде-къде" && Has(a + 1, SourcePos.Adverb) &&
                    Preposition(C(a + 2)) && Chain(i, a + 2))
                { rule = Rule.KadeKade; context.Add(Ref(a + 1, SourcePos.Adverb)); context.Add(Ref(a + 2, SourcePos.Preposition)); }
                else if (a == i + 1 && (C(a) is "напред-назад" or "насам-натам") && Predicate(i))
                {
                    if (Preposition(C(a + 1)) && Chain(i, a + 1))
                    { rule = Rule.Directional; context.Add(Ref(a + 1, SourcePos.Preposition)); }
                    else if (C(a + 1) == "и" && Has(a + 1, SourcePos.Conjunction) && Predicate(a + 2) && Chain(i, a + 2))
                    { rule = Rule.Directional; context.Add(Ref(a + 1, SourcePos.Conjunction)); context.Add(PredicateRef(a + 2)); }
                }
                else if (a + 2 == i && C(a) == "замалко" && C(a + 1) == "не" && Has(a + 1, SourcePos.Particle) &&
                    C(i) == "стъпи" && Predicate(i) && Chain(a, i))
                { rule = Rule.Zamalko; context.Add(Ref(a + 1, SourcePos.Particle)); }
                if (rule.HasValue) Emit(Role.Adverbial, rule.Value, a, a, [Surface(a)], context.ToImmutable());
            }
        }
        void Emit(Role role, Rule rule, int first, int last, ImmutableArray<Support> targets, ImmutableArray<Support> context)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Deterministic dispatch order. Different derivations are not silently deduplicated.
            output.Add(new(role, rule, words[first].Start,
                words[last].Start + words[last].Length - words[first].Start, targets, context));
        }
        Result ProductiveNominal()
        {
            int head = resolution.GraphSubjectWordIndex, predicate = resolution.PredicateWordIndex;
            if (head < 1 || predicate != words.Length - 1 || head != predicate - 1 || !words.Any(w => w.UsesGraph) ||
                resolution.Provenance.Length != words.Length)
                throw new ArgumentException("Unsupported bound nominal phrase topology.");
            var bound = new Dictionary<int, Support>();
            foreach (Support support in resolution.Provenance)
            { cancellationToken.ThrowIfCancellationRequested(); if (!bound.TryAdd(support.TokenIndex, support)) throw new ArgumentException("Duplicate nominal support."); }
            Support Bound(int index)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!bound.TryGetValue(words[index].TokenIndex, out Support? support) || support.ReadingIndices.Length == 0)
                    throw new ArgumentException("Nominal phrase needs every original bound support.");
                return support;
            }
            Support headSupport = Bound(head), predicateSupport = Bound(predicate);
            var attributes = ImmutableArray.CreateBuilder<Support>();
            var roles = ImmutableArray.CreateBuilder<Candidate>();
            for (int a = 0; a < head; a++)
            {
                Support attribute = Bound(a);
                attributes.Add(attribute);
                roles.Add(new(Role.Attribute, Rule.ProductiveNominalPhraseAttribute, words[a].Start, words[a].Length,
                    [attribute], [headSupport]));
            }
            roles.Insert(0, new(Role.Predicate, Rule.ProductiveNominalPhrasePredicate, words[predicate].Start,
                words[predicate].Length, [predicateSupport], [headSupport]));
            // Subject span covers the contiguous nominal phrase; target remains its one noun head.
            roles.Insert(1, new(Role.Subject, Rule.ProductiveNominalPhraseSubject, words[0].Start,
                words[head].Start + words[head].Length - words[0].Start, [headSupport],
                attributes.ToImmutable().Add(predicateSupport)));
            return new(Status.Calculated, words, roles.ToImmutable(), resolution);
        }

        int WordIndex(int tokenIndex)
        {
            for (int i = 0; i < words.Length; i++)
                if (words[i].TokenIndex == tokenIndex) return i;
            return -1;
        }
        Support SelectedSupport(ContextOverlayRoleSelection role, int wordIndex)
        {
            if (!Valid(wordIndex) || words[wordIndex].TokenIndex != role.TokenIndex ||
                words[wordIndex].Start != role.Start || words[wordIndex].Length != role.Length ||
                role.AlternativeIndices.Count == 0)
                throw new ArgumentException("Selected role needs the original token span and readings.");
            Support support = new(role.TokenIndex, role.AlternativeIndices.ToImmutableArray(), Basis.TypedFeatures);
            ValidateReference(support, wordIndex);
            return support;
        }
        void ValidateReferences(ImmutableArray<Support> refs)
        {
            if (refs.IsDefault) throw new ArgumentException("Unbound resolution evidence.");
            foreach (Support support in refs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ValidateReference(support, WordIndex(support.TokenIndex));
            }
        }
        void ValidateReference(Support support, int wordIndex)
        {
            if (!Valid(wordIndex) || support.ReadingIndices.IsDefault) throw new ArgumentException("Foreign support reference.");
            int previous = -1;
            foreach (int index in support.ReadingIndices)
            {
                if (index <= previous || index >= words[wordIndex].Projection.Length)
                    throw new ArgumentException("Invalid original reading ordinal.");
                previous = index;
            }
        }
    }

    private static bool IsNominal(SourcePos pos) => pos is SourcePos.Adjective or SourcePos.Noun or SourcePos.Numeral or SourcePos.ProperNoun or SourcePos.Pronoun;
    private static bool Cyrillic(char c) => c is >= 'Ѐ' and <= 'ӿ' or >= 'Ԁ' and <= 'ԯ';
    private static bool Copula(string c) => c is "съм" or "си" or "е" or "сме" or "сте" or "са" or "бях" or "беше" or "бяха" or "бъда" or "бъде";
    private static bool Preposition(string c) => BulgarianFunctionWords.HasAny(c, FunctionWordClasses.SyntaxRolePreposition);
    private static bool FutureClitic(string c) => BulgarianFunctionWords.HasAny(c, FunctionWordClasses.SyntaxFutureClitic);
    private static bool DaShort(string c) => BulgarianFunctionWords.HasAny(c, FunctionWordClasses.SyntaxDaShortClitic);
    private static bool Possessive(string c) => BulgarianFunctionWords.HasAny(c, FunctionWordClasses.SyntaxPossessiveClitic);
    private static bool DaTriple(string main, string clitic, string sub) => (main, clitic, sub) is
        ("искаха", "си", "върнат") or ("искаха", "ми", "кажат") or ("можеха", "си", "помогнат") or
        ("можеха", "му", "помогнат") or ("трябва", "им", "върнат");
    private static bool AttributeShape(string c, CancellationToken cancellationToken)
    {
        if (c.Length < 12) return false;
        foreach (char ch in c)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Cyrillic(ch)) return false;
        }
        if (c.StartsWith("непреот", StringComparison.Ordinal) && c.Contains("стъп", StringComparison.Ordinal) &&
            c.EndsWith("еният", StringComparison.Ordinal)) return true;
        if (!c.EndsWith("ен", StringComparison.Ordinal)) return false;
        string[] markers = ["тъмно", "светло", "ярко", "бледо", "лилав", "червен", "син", "зелен", "жълт", "север", "юж", "източ", "запад"];
        int matches = 0;
        foreach (string marker in markers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (c.Contains(marker, StringComparison.Ordinal)) matches++;
        }
        return matches >= 2;
    }
}
