using Noctis.Core.Terminology;

namespace Noctis.Core.Translation;

public sealed record EngineDescriptor(
    string Id,
    string Name,
    string Kind, // "free" | "llm"
    string Badge,
    bool SupportsStreaming,
    bool IsConfigured);

public sealed record TranslationRequest(
    string Text,
    string SourceLanguage,
    string TargetLanguage,
    string EngineId);

public sealed record TranslationResult(
    string TranslatedText,
    string EngineId,
    string EngineName,
    string DetectedSourceLanguage,
    string ResolvedTargetLanguage,
    long ElapsedMs,
    IReadOnlyList<MatchedGlossaryTerm>? MatchedTerms = null);

public interface ITranslationEngine
{
    string Id { get; }
    string Name { get; }
    bool SupportsStreaming { get; }

    Task<(string TranslatedText, string DetectedLanguage)> TranslateAsync(
        string text,
        string sourceLang,
        string targetLang,
        Action<string>? onDelta,
        CancellationToken cancellationToken);
}
