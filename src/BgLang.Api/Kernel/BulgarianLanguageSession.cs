using System.Runtime.CompilerServices;
using BgLang.Contracts;
using BgLang.Core;

namespace BgLang.Api;

/// <summary>One immutable package-bound facade for the Bulgarian language runtime.</summary>
public sealed class BulgarianLanguageSession : IDisposable
{
    private const int MaximumBound = 256;
    private const int MaximumTextLength = 65_536;
    private readonly BulgarianTokenizer _tokenizer = new();
    private readonly VerbFrameCatalog? _verbFrames;
    private readonly double _postverbalDirectObjectMaxRatio = VerbFrameCatalog.DefaultPostverbalDirectObjectMaxRatio;
    private RuntimePackageState? _package;

    private BulgarianLanguageSession(RuntimePackageState package) => _package = package;

    private BulgarianLanguageSession(RuntimePackageState package, VerbFrameCatalog? verbFrames, double postverbalDirectObjectMaxRatio)
    {
        _package = package;
        _verbFrames = verbFrames;
        _postverbalDirectObjectMaxRatio = postverbalDirectObjectMaxRatio;
    }

    /// <summary>Opens and fully validates a runtime session package.</summary>
    public static BulgarianLanguageSession Open(string manifestPath) =>
        new(RuntimePackageState.Open(manifestPath));

    internal static BulgarianLanguageSession Open(
        string manifestPath,
        VerbFrameCatalog? verbFrames,
        double postverbalDirectObjectMaxRatio = VerbFrameCatalog.DefaultPostverbalDirectObjectMaxRatio) =>
        new(RuntimePackageState.Open(manifestPath), verbFrames, postverbalDirectObjectMaxRatio);

    internal string? VerbFramesCatalogSha256 => GetPackage() is not null ? _verbFrames?.CatalogSha256 : null;

    internal string? VerbFramesSourceSha256 => GetPackage() is not null ? _verbFrames?.Data.Provenance.SourceSha256 : null;

    /// <summary>Deterministic identity of the validated package and both runtime components.</summary>
    public PackageProvenance Provenance => GetPackage().Provenance;

    /// <summary>Returns exact lexical owners, preserving homonyms and literal source metadata.</summary>
    public LexicalEntryLookup LookupLexicalEntries(string text, int limit = 32, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(text);
        ValidateBound(limit);
        RuntimePackageState package = GetPackage();
        return package.LexicalCatalog?.Lookup(package.Lexicon, text, limit, cancellationToken)
            ?? new(text, BulgarianTextNormalizer.NormalizeKey(text), false, [], false);
    }

    /// <summary>Returns one exact opaque owner identity, with explicit annotation availability.</summary>
    public LexicalEntryResult FindLexicalEntry(string entryId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(entryId);
        return GetPackage().LexicalCatalog?.Find(entryId) ?? new(false, null);
    }

    /// <summary>Returns candidate constructions from one exact opaque owner's accepted own forms.</summary>
    public WordConstructionResult GetWordConstructionCandidates(string entryId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(entryId);
        RuntimePackageState package = GetPackage();
        return WordConstructionAnalyzer.GetCandidates(package.Lexicon, package.LexicalCatalog, entryId, cancellationToken);
    }

    /// <summary>Returns all exact stress alternatives and conservatively accents unambiguous word tokens.</summary>
    /// <remarks>Written marks are observations; single-vowel inference does not predict sentence prosody.</remarks>
    public StressEvidence GetStressEvidence(string text, StressReadingSelection? selection = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > MaximumTextLength)
            throw new ArgumentException($"Input must not exceed {MaximumTextLength} UTF-16 characters.", nameof(text));
        if (selection is not null)
        {
            ArgumentNullException.ThrowIfNull(selection.EntryId);
            ArgumentNullException.ThrowIfNull(selection.Form);
        }
        RuntimePackageState package = GetPackage();
        return StressEvidenceAnalyzer.Analyze(text, package.Lexicon, package.LexicalCatalog,
            package.WordFormation, package.Provenance, selection, cancellationToken);
    }

    /// <summary>Performs exact, bounded prefix, or bounded suffix lookup over immutable minimal DAWGs.</summary>
    public IReadOnlyList<WordReading> Lookup(
        string text,
        LookupMode mode = LookupMode.Exact,
        int limit = 16)
    {
        ArgumentNullException.ThrowIfNull(text);
        ValidateBound(limit);
        IRuntimeLexicon index = GetPackage().Lexicon;
        return mode switch
        {
            LookupMode.Exact => BulgarianStressLookup.LookupExact(index, text, limit, out _),
            LookupMode.Prefix => index.FindByPrefix(text, limit),
            LookupMode.Suffix => index.FindBySuffix(text, limit),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unsupported lookup mode.")
        };
    }

    /// <summary>Returns nearest loaded-package forms with exact bounded OSA edit-distance evidence.</summary>
    public IReadOnlyList<FuzzyMatch> FindSimilar(
        string text,
        int maxDistance = 2,
        int limit = 10)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (maxDistance is < 0 or > 2)
            throw new ArgumentOutOfRangeException(nameof(maxDistance), maxDistance, "Distance must be between 0 and 2.");
        ValidateBound(limit);

        string normalized = BulgarianTextNormalizer.NormalizeKey(text);
        if (normalized.Length > MaximumBound)
            throw new ArgumentException($"Normalized input must not exceed {MaximumBound} UTF-16 characters.", nameof(text));
        return GetPackage().Lexicon.FindSimilarNormalized(normalized, maxDistance, limit);
    }

    /// <summary>Returns typed package readings and graph-backed base/state evidence for an unknown form.</summary>
    public WordAnalysis AnalyzeWord(string word, int maxReadings = 32) =>
        AnalyzeWord(word, maxReadings, CancellationToken.None);

    /// <summary>Analyzes one word with cooperative cancellation of linguistic work.</summary>
    public WordAnalysis AnalyzeWord(string word, int maxReadings, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(word);
        ValidateBound(maxReadings);
        return AnalyzeWordCore(word, maxReadings, null, null, null, null, null, cancellationToken, out _);
    }

    private WordAnalysis AnalyzeWordCore(string word, int maxReadings,
        UnknownMorphologyAnalyzer.ReplayBudget? textBudget, UnknownMorphologyAnalyzer.ReplayBudget? knownBaseBudget,
        UnknownMorphologyAnalyzer.ReplayBudget? baseTypeBudget, BinaryProofBudget? binaryBudget,
        GraphSearchBudget? graphBudget, CancellationToken cancellationToken,
        out BulgarianStressLookup.ExactInventory? exactInventory,
        UnknownMorphologyAnalyzer.DonorCache? donorCache = null, bool captureCompleteExact = false,
        bool captureOwnerPairing = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RuntimePackageState package = GetPackage();
        graphBudget ??= new GraphSearchBudget(262_144, cancellationToken);
        IReadOnlyList<WordReading> readings = BulgarianStressLookup.LookupExact(package.Lexicon, word,
            maxReadings, captureCompleteExact, out string normalized, out exactInventory, cancellationToken, captureOwnerPairing);
        WordDecomposition? baseEvidence = null;
        WordFormationAnalyzer.MorphologySearch? graphSearch = null;
        if (readings.Count == 0)
        {
            string graphSurface = word;
            bool graphSupport = package.WordFormation.HasGraphAccentProfiles &&
                BulgarianStressLookup.TryGetSupportKey(word, normalized, out graphSurface);
            if (!graphSupport) graphSurface = word;
            (WordDecomposition decomposition, graphSearch) = package.WordFormation.AnalyzePaths(
                graphSurface, package.Lexicon, maxReadings, binaryBudget, graphBudget);
            if (package.WordFormation.HasGraphAccentProfiles && word != decomposition.NormalizedWord &&
                BulgarianOrthography.IsWellFormedWord(word.AsSpan().Trim()))
                decomposition = BulgarianStressLookup.RestoreGraphSource(decomposition, word);
            if (decomposition.HasEvidence)
                baseEvidence = decomposition;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (readings.Count > 0) return new WordAnalysis(word, normalized, readings, baseEvidence);
        donorCache?.BeginUnknown(normalized);
        UnknownMorphologyAnalyzer.Result hypotheses = UnknownMorphologyAnalyzer.Analyze(word, normalized,
            package.Lexicon, package.WordFormation, package.Provenance.PackageId, maxReadings,
            textBudget ?? new(UnknownMorphologyAnalyzer.WordReplayLimit, wordLimit: UnknownMorphologyAnalyzer.WordReplayLimit,
                cancellationToken: cancellationToken), donorCache: donorCache);
        UnknownMorphologyAnalyzer.Result knownBases = UnknownMorphologyAnalyzer.AnalyzeKnownBases(word, normalized,
            package.Lexicon, package.WordFormation, package.Provenance.PackageId, maxReadings,
            knownBaseBudget ?? new(UnknownMorphologyAnalyzer.KnownBaseReplayLimit, wordLimit: UnknownMorphologyAnalyzer.KnownBaseReplayLimit,
                cancellationToken: cancellationToken), donorCache);
        UnknownMorphologyAnalyzer.Result baseTypes = UnknownMorphologyAnalyzer.Analyze(word, normalized,
            package.Lexicon, package.WordFormation, package.Provenance.PackageId, maxReadings,
            baseTypeBudget ?? new(UnknownMorphologyAnalyzer.BaseTypeReplayLimit,
                wordLimit: UnknownMorphologyAnalyzer.BaseTypeReplayLimit, cancellationToken: cancellationToken),
            baseOnly: true, donorCache: donorCache);
        cancellationToken.ThrowIfCancellationRequested();
        WordAnalysis result = new(word, normalized, readings, baseEvidence)
        {
            GraphCandidates = graphSearch?.Candidates ?? [],
            GraphSearchIncomplete = graphSearch?.Incomplete ?? false,
            GraphCandidatesTruncated = graphSearch?.Truncated ?? false,
            GraphExactRootCandidatesComplete = graphSearch?.GraphExactRootCandidatesComplete ?? false,
            Candidates = hypotheses.Candidates,
            CandidateSearchLimited = hypotheses.WorkLimited,
            CandidateEvidenceLimited = hypotheses.EvidenceLimited,
            KnownBaseCandidates = knownBases.Candidates,
            KnownBaseSearchLimited = knownBases.WorkLimited,
            BaseTypeCandidates = baseTypes.Candidates,
            BaseTypeSearchLimited = baseTypes.WorkLimited,
            BaseTypeEvidenceLimited = baseTypes.EvidenceLimited
        };
        return result with { GraphStress = GraphStressProjector.Project(result, package.Lexicon,
            package.LexicalCatalog, package.WordFormation, cancellationToken) };
    }

    /// <summary>Generates qualified accents through an explicitly selected lexical prototype and its guarded graph program.</summary>
    /// <remarks>A new lemma inherits the selected lexical accent class, not an accent inferred from its part of speech.</remarks>
    public GeneratedStressParadigm GenerateStressForms(string prototypeEntryId, string lemma, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prototypeEntryId);
        ArgumentNullException.ThrowIfNull(lemma);
        cancellationToken.ThrowIfCancellationRequested();
        RuntimePackageState package = GetPackage();
        string normalized = BulgarianTextNormalizer.NormalizeKey(lemma);
        if (normalized.Length > MaximumBound || !BulgarianOrthography.IsWellFormedWord(normalized))
            throw new ArgumentException("A well-formed word within the existing graph input bound is required.", nameof(lemma));
        return package.LexicalCatalog?.GenerateStressForms(prototypeEntryId, normalized, package.WordFormation, cancellationToken)
            ?? new(false, prototypeEntryId, null, normalized, null, null, package.WordFormation.SourceId, []);
    }

    /// <summary>Returns package forms from stored readings or explicitly declared productive paradigms.</summary>
    public IReadOnlyList<WordForm> GenerateForms(string lemma, int limit = 128)
    {
        ArgumentNullException.ThrowIfNull(lemma);
        ValidateBound(limit);
        return GetPackage().Lexicon.GenerateForms(lemma, limit);
    }

    /// <summary>Projects a qualified lexical accent transition from the word's actual reviewed decomposition.</summary>
    /// <remarks>Reviewed non-generating applications remain non-generating; this query does not license arbitrary suffix formations.</remarks>
    public DerivationalStressEvidence GetDerivationalStressEvidence(string word, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        WordDecomposition decomposition = DecomposeWord(word);
        cancellationToken.ThrowIfCancellationRequested();
        return DerivationalAccent.Project(decomposition);
    }

    /// <summary>Composes licensed paths from an exact typed lemma anchor, shortest first, with evidence and semantic diversity within each depth tier.</summary>
    /// <remarks>The limit also bounds discovery; larger limits can discover additional paths.</remarks>
    public IReadOnlyList<WordDerivation> DeriveWords(string lemma, int limit = 16)
    {
        ArgumentNullException.ThrowIfNull(lemma);
        ValidateBound(limit);
        RuntimePackageState package = GetPackage();
        string normalized = BulgarianTextNormalizer.NormalizeKey(lemma);
        if (normalized.Length > MaximumBound)
            throw new ArgumentException($"Normalized input must not exceed {MaximumBound} UTF-16 characters.", nameof(lemma));
        return package.WordFormation.Derive(normalized, package.Lexicon, limit);
    }

    /// <summary>
    /// Returns exact-first covers, then two-part covers with one lexical exact anchor and one
    /// uniquely licensed productive graph segment, without claiming syntax validity.
    /// </summary>
    public IReadOnlyList<WordSegmentationCandidate> SegmentWord(
        string text,
        int limit = 5,
        int maxSegments = 5)
    {
        ArgumentNullException.ThrowIfNull(text);
        RuntimePackageState package = GetPackage();
        return ExactWordSegmenter.Segment(
            package.Lexicon,
            text,
            limit,
            maxSegments,
            surface => package.WordFormation.TryDeriveUniqueProductiveSingleGenericEdge(
                surface,
                package.Lexicon));
    }

    /// <summary>Tokenizes bounded Bulgarian text and analyzes every word token exactly once per surface.</summary>
    public TextAnalysis AnalyzeText(string text) => AnalyzeText(text, CancellationToken.None);

    /// <summary>Analyzes text with request-local ordinary donor reuse and cooperative cancellation.</summary>
    public TextAnalysis AnalyzeText(string text, CancellationToken cancellationToken)
        => AnalyzeText(text, false, cancellationToken);

    /// <summary>Optionally includes four advisory unknown-context proper-name lanes without selecting exact readings.</summary>
    public TextAnalysis AnalyzeText(string text, bool includeUnknownContextProperNames, CancellationToken cancellationToken)
        => AnalyzeText(text, includeUnknownContextProperNames, default, cancellationToken);

    /// <summary>Analyzes complete readings with bounded context, syntax and individually requested diagnostic advice.</summary>
    public TextAnalysis AnalyzeText(string text, bool includeUnknownContextProperNames,
        TextContextOptions contextOptions, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > MaximumTextLength)
            throw new ArgumentException($"Input must not exceed {MaximumTextLength} UTF-16 characters.", nameof(text));
        if (contextOptions.Continuation is { } continuationRequest)
        {
            ValidateBound(continuationRequest.Limit, nameof(continuationRequest.Limit));
            if (!Enum.IsDefined(continuationRequest.Target))
                throw new ArgumentOutOfRangeException(nameof(continuationRequest.Target));
            TextContinuationAnalyzer.ValidateCaret(text, continuationRequest.Caret, cancellationToken);
        }
        Dictionary<string, (WordAnalysis Display, BulgarianStressLookup.ExactInventory Exact)> memo =
            new(StringComparer.Ordinal);
        RuntimePackageState package = GetPackage();
        UnknownMorphologyAnalyzer.DonorCache donorCache = new(package.Lexicon, package.WordFormation);
        BinaryProofBudget binaryBudget = new(cancellationToken: cancellationToken);
        GraphSearchBudget graphBudget = new(524_288, cancellationToken);
        UnknownMorphologyAnalyzer.ReplayBudget candidateBudget = new(
            UnknownMorphologyAnalyzer.WordReplayLimit * UnknownMorphologyAnalyzer.TextAnalysisLimit,
            UnknownMorphologyAnalyzer.TextAnalysisLimit, UnknownMorphologyAnalyzer.WordReplayLimit, cancellationToken);
        UnknownMorphologyAnalyzer.ReplayBudget knownBaseBudget = new(
            UnknownMorphologyAnalyzer.KnownBaseReplayLimit * UnknownMorphologyAnalyzer.TextKnownBaseLimit,
            UnknownMorphologyAnalyzer.TextKnownBaseLimit, UnknownMorphologyAnalyzer.KnownBaseReplayLimit, cancellationToken);
        UnknownMorphologyAnalyzer.ReplayBudget baseTypeBudget = new(
            UnknownMorphologyAnalyzer.BaseTypeReplayLimit * UnknownMorphologyAnalyzer.TextAnalysisLimit,
            UnknownMorphologyAnalyzer.TextAnalysisLimit, UnknownMorphologyAnalyzer.BaseTypeReplayLimit, cancellationToken);
        bool capturesOwners = contextOptions.IncludeWordConstructions || contextOptions.IncludeGrammarEvidence;
        WordAnalysis AnalyzeCached(string surface)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!memo.TryGetValue(surface, out var cached))
            {
                WordAnalysis display = AnalyzeWordCore(surface, 32, candidateBudget, knownBaseBudget, baseTypeBudget, binaryBudget, graphBudget,
                    cancellationToken, out var exact, donorCache, captureCompleteExact: true,
                    captureOwnerPairing: capturesOwners);
                cancellationToken.ThrowIfCancellationRequested();
                cached = (display, exact!);
                memo.Add(surface, cached);
            }

            return cached.Display;
        }

        IReadOnlyList<TokenAnalysis> tokens = Array.AsReadOnly(_tokenizer.Tokenize(text, AnalyzeCached).ToArray());
        TextReadingInventory readingInventory = TextReadingInventorySnapshot.Create(text, tokens, memo, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<SentenceSpan> sentences = Array.AsReadOnly(SentenceBoundaryDetector.Split(text, tokens, readingInventory).ToArray());
        cancellationToken.ThrowIfCancellationRequested();
        SpellingCandidateCache spellingCache = new(package.Lexicon);
        ProperNameEvidence properNames = ProperNameAnalyzer.Analyze(text, tokens, sentences, readingInventory,
            includeUnknownContextProperNames, cancellationToken);
        foreach (ProperNameCandidate candidate in properNames.Candidates)
            foreach (TextReadingReference support in candidate.ExactSupports.Concat(candidate.ContextSupports))
            {
                cancellationToken.ThrowIfCancellationRequested();
                _ = TextReadingInventorySnapshot.RequireSupport(readingInventory, support.TokenIndex, support.CompleteReadingIndex);
            }
        List<TextDiagnostic> collectedDiagnostics = [];
        void AddDiagnostics(Func<IEnumerable<TextDiagnostic>> analyze)
        {
            cancellationToken.ThrowIfCancellationRequested();
            collectedDiagnostics.AddRange(analyze());
            cancellationToken.ThrowIfCancellationRequested();
        }
        AddDiagnostics(() => BasicSentenceShapeAnalyzer.Analyze(text, sentences));
        TextSpellingEvidence spelling = TextSpellingAnalyzer.Analyze(tokens, spellingCache, cancellationToken);
        AddDiagnostics(() => SpellingProjectionAnalyzer.Analyze(tokens, package.Lexicon, cancellationToken, spellingCache, sentences));
        AddDiagnostics(() => WordFormationEvidenceAnalyzer.Analyze(tokens));
        AddDiagnostics(() => PronounVerbAgreementAnalyzer.Analyze(tokens, sentences, package.Lexicon));
        AddDiagnostics(() => PrepositionComplementAnalyzer.Analyze(tokens, sentences, package.Lexicon, cancellationToken));
        AddDiagnostics(() => ArticleCoverageEvidenceAnalyzer.Analyze(text, tokens, sentences, package.Lexicon));
        AddDiagnostics(() => HyphenatedDegreeEvidenceAnalyzer.Analyze(tokens, package.Lexicon));
        AddDiagnostics(() => ProperNameEvidenceAnalyzer.Analyze(text, tokens, package.Lexicon));
        AddDiagnostics(() => ReviewedVerbCliticPredicateGroupAnalyzer.Analyze(
            tokens, sentences, package.Lexicon, package.WordFormation));
        AddDiagnostics(() => StyleRepetitionAnalyzer.Analyze(text, tokens));
        TextDiagnostic[] diagnostics = collectedDiagnostics
            .OrderBy(diagnostic => diagnostic.Start)
            .ThenBy(diagnostic => diagnostic.Length)
            .ThenBy(diagnostic => diagnostic.Code, StringComparer.Ordinal)
            .ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        TextAnalysis analysis = new(text, tokens)
        {
            Sentences = sentences,
            ReadingInventory = readingInventory,
            Metrics = TextMetricsAnalyzer.Analyze(tokens, sentences, cancellationToken),
            Spelling = spelling,
            Profile = DocumentReadingProfileAnalyzer.Calculate(tokens, readingInventory, cancellationToken),
            ProperNames = properNames,
            Lexical = package.LexicalCatalog?.Analyze(text, tokens, package.Lexicon, cancellationToken) ?? new(false, [], []),
            Phonetics = BulgarianPhoneticAnalyzer.Analyze(
                text, tokens, package.Lexicon, package.WordFormation, package.LexicalStress, cancellationToken),
            Diagnostics = diagnostics
        };
        MorphologyEvidenceProjection.View morphology = MorphologyEvidenceProjection.Create(analysis, cancellationToken);
        var predicates = TextPredicateLinkAnalyzer.Calculate(analysis, morphology, cancellationToken);
        analysis = analysis with
        {
            PredicateLinks = predicates.Evidence,
            Diagnostics = predicates.Diagnostics.Count == 0 ? analysis.Diagnostics : Array.AsReadOnly(
                analysis.Diagnostics.Concat(predicates.Diagnostics).OrderBy(d => d.Start).ThenBy(d => d.Length)
                    .ThenBy(d => d.Code, StringComparer.Ordinal).ToArray())
        };
        analysis = analysis with { Spelling = TextSpellingAnalyzer.WithContext(analysis, morphology, cancellationToken) };
        Dictionary<string, BulgarianStressLookup.ExactInventory>? frameOwners = null;
        Dictionary<int, OwnerVerbValency>? valencyMemo = null;
        BulgarianStressLookup.ExactInventory? TryGetOwnerPairedExact(string surfaceWord)
        {
            if (!memo.TryGetValue(surfaceWord, out var acquired)) return null;
            var exact = acquired.Exact;
            if (!capturesOwners)
            {
                frameOwners ??= new(StringComparer.Ordinal);
                if (!frameOwners.TryGetValue(surfaceWord, out exact))
                {
                    _ = BulgarianStressLookup.LookupExact(package.Lexicon, surfaceWord, int.MaxValue, true,
                        out _, out var paired, cancellationToken, captureOwnerPairing: true);
                    exact = paired!;
                    if (exact.ResolvedKey != acquired.Exact.ResolvedKey ||
                        exact.ResolvedReadings.Count != acquired.Exact.ResolvedReadings.Count)
                        throw new InvalidOperationException("Frame owner lookup did not preserve the original exact route.");
                    frameOwners.Add(surfaceWord, exact);
                }
            }
            return exact;
        }
        bool DirectObjectFrame(ContextLanes.TokenView predicate, IReadOnlyList<int> readings)
        {
            if (package.LexicalCatalog is not { } catalog || predicate.Token.Analysis is not { } original ||
                TryGetOwnerPairedExact(original.Word) is not { } exact) return false;
            return readings.Count > 0 && readings.All(index =>
                predicate.Readings[index].Reading is { } row &&
                exact.RequireOwnerOrdinal(index, row, cancellationToken) is int owner &&
                catalog.DeclaresSingleDirectObjectFrame(owner, cancellationToken));
        }
        (int? OwnerOrdinal, OwnerVerbValency Valency) VerbAuthority(
            ContextLanes.TokenView verbWord, int completeReadingIndex, CancellationToken ct)
        {
            ContextLanes.ReadingView row = verbWord.Readings[completeReadingIndex];
            if (verbWord.Token.Analysis is { } original &&
                row.Reading is { } raw &&
                TryGetOwnerPairedExact(original.Word) is { } exact &&
                exact.RequireOwnerOrdinal(completeReadingIndex, raw, ct) is int owner)
            {
                if (package.LexicalCatalog is { } catalog)
                {
                    valencyMemo ??= [];
                    if (!valencyMemo.TryGetValue(owner, out OwnerVerbValency cached))
                    {
                        cached = catalog.ClassifyVerbOwnerValency(owner, package.Lexicon, _verbFrames, ct);
                        valencyMemo[owner] = cached;
                    }
                    return (owner, cached);
                }
                if (_verbFrames is not null &&
                    _verbFrames.GetByLemma(row.Lemma).Any(e => e.NonReflexiveDirectObjectFrameRatio is > 0.0))
                {
                    return (owner, OwnerVerbValency.AttestedTransitiveAny);
                }
                return (owner, OwnerVerbValency.OpenUnattested);
            }
            if (_verbFrames is not null &&
                _verbFrames.GetByLemma(row.Lemma).Any(e => e.NonReflexiveDirectObjectFrameRatio is > 0.0))
            {
                return (null, OwnerVerbValency.AttestedTransitiveAny);
            }
            return (null, OwnerVerbValency.OpenUnattested);
        }
        Dictionary<string, IReadOnlyList<TextReadingSnapshot>> counterpartMemo = new(StringComparer.Ordinal);
        Dictionary<string, BulgarianStressLookup.ExactInventory>? repairMemo =
            contextOptions.IncludeGrammarEvidence ? new(StringComparer.Ordinal) : null;
        BulgarianStressLookup.ExactInventory Acquire(string surface)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (memo.TryGetValue(surface, out var acquired)) return acquired.Exact;
            if (repairMemo is not null && repairMemo.TryGetValue(surface, out var exact)) return exact;
            _ = BulgarianStressLookup.LookupExact(package.Lexicon, surface, int.MaxValue, true,
                out _, out var complete, cancellationToken, captureOwnerPairing: repairMemo is not null);
            repairMemo?.Add(surface, complete!);
            return complete!;
        }
        IReadOnlyList<TextReadingSnapshot> ExactCounterpart(string surface)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (counterpartMemo.TryGetValue(surface, out var captured)) return captured;
            var exact = Acquire(surface);
            List<TextReadingSnapshot> rows = [];
            foreach (WordReading reading in exact.ResolvedReadings)
            {
                cancellationToken.ThrowIfCancellationRequested();
                rows.Add(new(reading, reading.Features));
            }
            captured = rows.AsReadOnly();
            counterpartMemo.Add(surface, captured);
            return captured;
        }
        var (context, syntax, clauseMaps, articleTargets, nominalRepairArticles, ownedCopularBySentence) =
            TextContextAnalyzer.CalculateWithArtifacts(analysis, contextOptions, cancellationToken, morphology,
                _verbFrames, _postverbalDirectObjectMaxRatio, DirectObjectFrame, ExactCounterpart, VerbAuthority);
        TextContinuationEvidence? continuation = contextOptions.Continuation is { } requested
            ? TextContinuationAnalyzer.Calculate(analysis, morphology, package.Lexicon, requested, cancellationToken) : null;
        IReadOnlyList<TextDiagnostic> graphDiagnostics = TextContextAnalyzer.GraphAgreementDiagnostics(
            context, cancellationToken, analysis.Diagnostics);
        var predicative = PredicativeGrammarEvidence.Bind(analysis, morphology, includeNominalReview: true, cancellationToken,
            sharedClauseMaps: clauseMaps, precomputedCopularClauses: ownedCopularBySentence);
        if (contextOptions.IncludeNominalConstructions) analysis = analysis with
        {
            NominalConstructions = TextNominalConstructionAnalyzer.Calculate(
                analysis, morphology, spellingCache, cancellationToken, predicativeFrames: predicative)
        };
        List<NominalGrammarRules.AttributeMatch>? attributeGrammar = contextOptions.IncludeGrammarEvidence ? [] : null;
        List<TextGrammarMatch>? numeralGrammar = contextOptions.IncludeGrammarEvidence ? [] : null;
        IReadOnlyList<TextDiagnostic> localAttributeDiagnostics =
            TextContextAnalyzer.LocalAttributeAgreementDiagnostics(analysis, cancellationToken, morphology, attributeGrammar,
                includeOpenNominal: contextOptions.IncludeGrammarEvidence, predicativeFrames: predicative,
                numeralGrammar: numeralGrammar);
        var primaryGraph = graphDiagnostics.Where(d => d.RuleId != ClauseFusionAnalyzer.AgreementLane).ToArray();
        var fusionGraph = graphDiagnostics.Where(d => d.RuleId == ClauseFusionAnalyzer.AgreementLane).ToArray();
        var primaryTargets = analysis.Diagnostics.Concat(primaryGraph)
            .Select(d => (d.Code, d.Start, d.Length)).ToHashSet();
        var predicativeDiagnostics = predicative.SelectMany(PredicativeGrammarEvidence.Diagnostics).Where(d =>
            !primaryTargets.Contains((d.Code, d.Start, d.Length)) &&
            !(d.Code == ContextLanes.ProductiveGraphMismatch &&
                primaryTargets.Contains(("pronoun_verb_agreement_mismatch", d.Start, d.Length)))).ToArray();
        var preFusionTargets = primaryTargets.Concat(predicativeDiagnostics.Select(d => (d.Code, d.Start, d.Length))).ToHashSet();
        var retainedFusionGraph = fusionGraph.Where(d => !preFusionTargets.Contains((d.Code, d.Start, d.Length))).ToArray();
        var existingTargets = preFusionTargets.Concat(retainedFusionGraph.Select(d => (d.Code, d.Start, d.Length))).ToHashSet();
        TextDiagnostic[] relationDiagnostics = primaryGraph
            .Concat(predicativeDiagnostics)
            .Concat(retainedFusionGraph)
            .Concat(localAttributeDiagnostics.Where(d => !existingTargets.Contains((d.Code, d.Start, d.Length))))
            .ToArray();
        if (relationDiagnostics.Length > 0) analysis = analysis with
        {
            Diagnostics = Array.AsReadOnly(analysis.Diagnostics.Concat(relationDiagnostics).OrderBy(d => d.Start)
                .ThenBy(d => d.Length).ThenBy(d => d.Code, StringComparer.Ordinal).ToArray())
        };
        IReadOnlyList<TextDiagnostic> countDiagnostics = TextCountConstructionAnalyzer.Calculate(
            analysis, morphology, ExactCounterpart, cancellationToken);
        if (countDiagnostics.Count > 0) analysis = analysis with
        {
            Diagnostics = Array.AsReadOnly(analysis.Diagnostics.Concat(countDiagnostics).OrderBy(d => d.Start)
                .ThenBy(d => d.Length).ThenBy(d => d.Code, StringComparer.Ordinal).ToArray())
        };
        List<TextGrammarMatch>? grammarMatches = null;
        if (attributeGrammar is not null)
        {
            var selectedSubjects = context.Sentences.SelectMany(sentence => sentence.SelectedRoles)
                .Where(role => role.Role == TextContextRole.Subject).Select(role => role.TokenIndex).ToHashSet();
            var repairArticles = nominalRepairArticles.GroupBy(role => (role.FirstTokenIndex, role.HeadTokenIndex))
                .Where(group => group.Select(role => role.Kind).Distinct().Count() == 1)
                .ToDictionary(group => group.Key, group => (ClauseFusionAnalyzer.ArticleExpectationKind?)group.First().Kind);
            var framesByController = predicative.Where(frame => frame.Controller?.Phrase is not null)
                .GroupBy(frame => frame.Controller!.Head.OriginalIndex)
                .ToDictionary(group => group.Key, group => group.First());
            grammarMatches = attributeGrammar.Select(match =>
            {
                int head = match.Binding.Head.Word.OriginalIndex;
                return NominalGrammarEvidence.Explain(match, package.Lexicon, Acquire, selectedSubjects.Contains(head),
                    framesByController.GetValueOrDefault(head), cancellationToken,
                    repairArticles.GetValueOrDefault((match.Binding.Participants[0].Word.OriginalIndex, head)));
            }).ToList();
            grammarMatches.AddRange(numeralGrammar!);
            grammarMatches.AddRange(predicative.SelectMany(frame =>
                PredicativeGrammarEvidence.Explain(frame, package.Lexicon, Acquire, cancellationToken)));
            var fusionGrammar = ClauseFusionAnalyzer.ExplainGrammar(analysis, context, grammarMatches).ToArray();
            var provenAttrPairs = fusionGrammar
                .Where(m => m.RuleId == NominalGrammarRules.AttributeId && m.Assessment == TextGrammarAssessment.Mismatch)
                .SelectMany(m => m.ControllerTokenIndices.SelectMany(c => m.DependentTokenIndices.Select(d => (c, d))))
                .ToHashSet();
            if (provenAttrPairs.Count > 0)
                grammarMatches.RemoveAll(m => m.RuleId == NominalGrammarRules.AttributeId &&
                    m.Assessment == TextGrammarAssessment.Ambiguous &&
                    m.ControllerTokenIndices.Any(c => m.DependentTokenIndices.Any(d => provenAttrPairs.Contains((c, d)))));
            var provenPredDeps = fusionGrammar
                .Where(m => m.RuleId != NominalGrammarRules.AttributeId && m.Assessment == TextGrammarAssessment.Mismatch)
                .SelectMany(m => m.DependentTokenIndices.Select(d => (m.RuleId, d)))
                .ToHashSet();
            if (provenPredDeps.Count > 0)
                grammarMatches.RemoveAll(m => m.Assessment == TextGrammarAssessment.Ambiguous &&
                    m.DependentTokenIndices.Any(d => provenPredDeps.Contains((m.RuleId, d))));
            grammarMatches.AddRange(fusionGrammar);
        }
        var article = TextValidationAnalyzer.ApplyPrepositionalArticles(analysis, ExactCounterpart, cancellationToken, morphology, grammarMatches, precomputedArticleTargets: articleTargets);
        analysis = article.Analysis;
        TextValidationEvidence validation = TextValidationAnalyzer.Analyze(analysis, context, syntax,
            contextOptions, cancellationToken, ExactCounterpart, localArticleFacts: article.LocalFacts,
            directObjectFrame: DirectObjectFrame, verbAuthority: VerbAuthority,
            verbFrames: _verbFrames, postverbalDirectObjectMaxRatio: _postverbalDirectObjectMaxRatio);
        if (countDiagnostics.Count > 0) validation = validation with
        {
            Diagnostics = Array.AsReadOnly(validation.Diagnostics.Concat(countDiagnostics.Select(d => new TextValidationDiagnostic(
                d.Code, d.Start, d.Length, "reviewed_lexical_quantity;complete_exact_readings;" + d.RuleId +
                ";known_counterpart=" + d.ProjectedText + ";candidate_only;no_automatic_rewrite", d.Readings!)))
                .OrderBy(d => d.Start).ThenBy(d => d.Length).ThenBy(d => d.Code, StringComparer.Ordinal).ToArray())
        };
        TextWordConstructionEvidence? constructions = contextOptions.IncludeWordConstructions
            ? WordConstructionAnalyzer.AnalyzeText(analysis, package.Lexicon, package.LexicalCatalog,
                lookupText => memo.TryGetValue(lookupText, out var acquired) ? acquired.Exact :
                    throw new InvalidOperationException("Construction acquisition is outside the actual text memo."), cancellationToken)
            : null;
        cancellationToken.ThrowIfCancellationRequested();
        return analysis with
        {
            Context = context, Syntax = syntax, Validation = validation, WordConstructions = constructions, Continuation = continuation,
            Grammar = grammarMatches is null ? null : new("typed-grammar.v1", NominalGrammarRules.Catalog,
                Array.AsReadOnly(grammarMatches.OrderBy(match => match.Start).ThenBy(match => match.Length)
                    .ThenBy(match => match.RuleId, StringComparer.Ordinal).ToArray()))
        };
    }

    /// <summary>Returns reviewed typed graph segmentation evidence for a surface.</summary>
    public WordDecomposition DecomposeWord(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        RuntimePackageState package = GetPackage();
        return package.WordFormation.Decompose(word, package.Lexicon);
    }

    public void Dispose() => Interlocked.Exchange(ref _package, null)?.Dispose();

    private RuntimePackageState GetPackage() =>
        _package ?? throw new ObjectDisposedException(nameof(BulgarianLanguageSession));

    private static void ValidateBound(
        int value,
        [CallerArgumentExpression(nameof(value))] string? parameterName = null)
    {
        if (value is < 1 or > MaximumBound)
            throw new ArgumentOutOfRangeException(parameterName, value, $"Bound must be between 1 and {MaximumBound}.");
    }
}
