using System.Text;
using System.Text.RegularExpressions;

namespace Barbarian.Core;

public enum LogSeverity { Normal, Warning, Error, Detail }

public sealed record LogLine(int Index, string Text, LogSeverity Severity, LogSeverity GroupSeverity, string Terminator);

public sealed record BuildLogSnapshot(
    IReadOnlyList<LogLine> Lines, int WarningCount, int ErrorCount, bool ShowWarnings, bool ShowErrors, int? FirstErrorIndex);

public sealed partial class BuildLog
{
    private sealed class Group
    {
        public LogSeverity Severity { get; set; }
        public bool InHints { get; set; }

        public void Reset()
        {
            Severity = LogSeverity.Normal;
            InHints = false;
        }
    }

    private readonly object sync = new();
    private readonly Group standardOutput = new();
    private readonly Group standardError = new();
    private readonly List<LogLine> allLines = [];
    private readonly List<LogLine> errorLines = [];
    private readonly List<LogLine> warningLines = [];
    private readonly List<LogLine> diagnosticLines = [];
    private bool showWarnings;
    private bool showErrors;
    private int warningCount;
    private int errorCount;
    private int? firstErrorIndex;

    public event Action? Changed;

    public void Append(string text) => Append(text, Environment.NewLine, isStandardError: false);

    internal void AppendStepHeader(string text)
    {
        var clean = TerminalCodes().Replace(text, "");
        lock (sync)
        {
            standardOutput.Reset();
            standardError.Reset();
            allLines.Add(new LogLine(allLines.Count, clean, LogSeverity.Normal, LogSeverity.Normal, Environment.NewLine));
        }

        BuildEvents.Raise(Changed);
    }

    public void SetFilters(bool showErrors, bool showWarnings)
    {
        lock (sync)
        {
            if (this.showErrors == showErrors && this.showWarnings == showWarnings)
            {
                return;
            }

            this.showErrors = showErrors;
            this.showWarnings = showWarnings;
        }

        BuildEvents.Raise(Changed);
    }

    public BuildLogSnapshot Snapshot(int? maximumLines = null)
    {
        lock (sync)
        {
            var visible = VisibleLines();
            var firstIndex = maximumLines is { } maximum ? Math.Max(0, visible.Count - Math.Max(0, maximum)) : 0;
            var lines = new LogLine[visible.Count - firstIndex];
            visible.CopyTo(firstIndex, lines, 0, lines.Length);
            return new BuildLogSnapshot(Array.AsReadOnly(lines), warningCount, errorCount, showWarnings, showErrors, firstErrorIndex);
        }
    }

    public string GetVisibleText()
    {
        lock (sync)
        {
            var text = new StringBuilder();
            var visible = VisibleLines();
            for (var index = 0; index < visible.Count; index++)
            {
                var line = visible[index];
                text.Append(line.Text).Append(line.Terminator);
                if (line.Terminator.Length == 0 && index < visible.Count - 1)
                {
                    text.AppendLine();
                }
            }

            return text.ToString();
        }
    }

    internal bool HasFailureDiagnostic
    {
        get
        {
            lock (sync)
            {
                return errorCount > 0;
            }
        }
    }

    internal void Append(string raw, string terminator, bool isStandardError)
    {
        var clean = TerminalCodes().Replace(raw, "");
        lock (sync)
        {
            var group = isStandardError ? standardError : standardOutput;
            var hintHeading = clean.TrimStart().StartsWith("Hints:", StringComparison.OrdinalIgnoreCase);
            var continuation = (group.InHints || group.Severity != LogSeverity.Normal) &&
                               (clean.Length == 0 || char.IsWhiteSpace(clean[0]));
            var severity = hintHeading ? LogSeverity.Detail : Recognize(clean, raw, allowColor: !continuation);
            if (severity is LogSeverity.Error or LogSeverity.Warning)
            {
                group.Severity = severity;
                group.InHints = false;
                if (severity == LogSeverity.Error)
                {
                    errorCount++;
                    firstErrorIndex ??= allLines.Count;
                }
                else
                {
                    warningCount++;
                }
            }
            else if (hintHeading)
            {
                group.InHints = true;
                severity = LogSeverity.Detail;
            }
            else if (continuation)
            {
                severity = LogSeverity.Detail;
            }
            else
            {
                group.Reset();
            }

            var line = new LogLine(allLines.Count, clean, severity, group.Severity, terminator);
            allLines.Add(line);
            if (group.Severity == LogSeverity.Error)
            {
                errorLines.Add(line);
                diagnosticLines.Add(line);
            }
            else if (group.Severity == LogSeverity.Warning)
            {
                warningLines.Add(line);
                diagnosticLines.Add(line);
            }

            if (group.InHints && string.IsNullOrWhiteSpace(clean))
            {
                group.Reset();
            }
        }

        BuildEvents.Raise(Changed);
    }

    private List<LogLine> VisibleLines() => (showErrors, showWarnings) switch
    {
        (true, true) => diagnosticLines,
        (true, false) => errorLines,
        (false, true) => warningLines,
        _ => allLines
    };

    private static LogSeverity Recognize(string text, string raw, bool allowColor)
    {
        var diagnostic = DiagnosticLabel().Match(text);
        if (diagnostic.Success)
        {
            var severity = diagnostic.Groups["severity"].Value;
            return severity.StartsWith("warn", StringComparison.OrdinalIgnoreCase) ? LogSeverity.Warning : LogSeverity.Error;
        }

        if (BariFailure().IsMatch(text) || ExceptionHeader().IsMatch(text))
        {
            return LogSeverity.Error;
        }

        if (!allowColor)
        {
            return LogSeverity.Normal;
        }

        var color = LeadingSeverityColor().Match(raw).Groups["color"].Value;
        return color switch
        {
            "31" or "91" => LogSeverity.Error,
            "33" or "93" => LogSeverity.Warning,
            _ => LogSeverity.Normal
        };
    }

    [GeneratedRegex(@"^\s*(?:\[(?<severity>warning|warn|error|err|fatal error)\](?:\s|$)|(?<severity>warning|warn|error|err|fatal error)\s*:)|(?:^|\s|:)(?<severity>warning|error|fatal error)\s+[A-Z][A-Z0-9._-]*\d+\s*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiagnosticLabel();

    [GeneratedRegex(@"\bhas cycle\b|^\s*(?:\[[^\]]+\]\s*)?no results\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BariFailure();

    [GeneratedRegex(@"^\s*(?:Unhandled exception\.\s+)?(?:[A-Za-z_]\w*\.)+(?:[A-Za-z_]\w*)?Exception:", RegexOptions.CultureInvariant)]
    private static partial Regex ExceptionHeader();

    [GeneratedRegex(@"\x1b\[[0-?]*[ -/]*[@-~]|\x1b\][^\x07\x1b]*(?:\x07|\x1b\\)|\x1b[@-_]", RegexOptions.CultureInvariant)]
    private static partial Regex TerminalCodes();

    [GeneratedRegex(@"^\s*\x1b\[(?:[0-9]+;)*(?<color>31|33|91|93)(?:;[0-9]+)*m", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingSeverityColor();
}
