namespace JwSteel.Core.Analysis;

/// <summary>解析の進行状況（画面のログ・進捗表示用）</summary>
public interface IAnalysisReporter
{
    void Message(string text);
    void StepStarted(string name, int index, int total);
    void StepFinished(string name, int index, int total, long elapsedMs, string? summary);
}

public sealed class NullReporter : IAnalysisReporter
{
    public static readonly NullReporter Instance = new();
    public void Message(string text) { }
    public void StepStarted(string name, int index, int total) { }
    public void StepFinished(string name, int index, int total, long elapsedMs, string? summary) { }
}

/// <summary>解析のどのステップで失敗したかを伝える例外</summary>
public sealed class AnalysisStepException : Exception
{
    public string StepName { get; }
    public AnalysisStepException(string stepName, Exception inner)
        : base($"「{stepName}」で失敗しました: {inner.Message}", inner) => StepName = stepName;
}
