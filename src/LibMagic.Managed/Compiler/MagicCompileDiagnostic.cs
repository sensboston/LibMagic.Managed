// Upstream: src/apprentice.c, src/funcs.c, src/print.c
// (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Diagnostics raised while parsing magic(5) text: file_error(), file_magerror()
// and file_magwarn() (src/funcs.c:213-254, src/print.c:250-297). Line numbers in
// comments refer to the upstream tree at tag FILE5_48.

namespace LibMagic.Managed.Compiler;

/// <summary>
/// Severity of a diagnostic, mirroring the upstream split between the three
/// reporting helpers.
/// </summary>
internal enum MagicDiagnosticSeverity
{
    /// <summary><c>file_magerror()</c>: fatal, prefixed with <c>line N:</c> when printed.</summary>
    Error = 0,

    /// <summary><c>file_magwarn()</c>: warning, non-fatal, prefixed with <c>Warning: </c>.</summary>
    Warning = 1,
}

/// <summary>
/// One diagnostic produced while parsing a magic file.
/// </summary>
/// <remarks>
/// Upstream has no structured diagnostic type: <c>file_error()</c>,
/// <c>file_magerror()</c> and <c>file_magwarn()</c> print straight to stderr and
/// keep only the first error in <c>ms-&gt;o.buf</c> (src/funcs.c:214-231). This
/// type keeps the same information per occurrence: the message text (the
/// printf format and its arguments already applied), the magic file name, and
/// the physical line number. The text is the upstream text, character for
/// character, so callers can compare it with upstream stderr output.
/// </remarks>
internal sealed class MagicCompileDiagnostic
{
    internal MagicCompileDiagnostic(
        MagicDiagnosticSeverity severity,
        string message,
        string fileName,
        uint lineNumber)
    {
        Severity = severity;
        Message = message;
        FileName = fileName;
        LineNumber = lineNumber;
    }

    /// <summary>Gets the severity, i.e. which upstream helper raised the diagnostic.</summary>
    public MagicDiagnosticSeverity Severity { get; }

    /// <summary>
    /// Gets the upstream message text without the <c>Warning: </c> prefix and without
    /// the <c>file, line: </c> prefix that <c>file_magwarn()</c> prints.
    /// </summary>
    public string Message { get; }

    /// <summary>Gets the magic file the diagnostic refers to (<c>ms-&gt;file</c>).</summary>
    public string FileName { get; }

    /// <summary>Gets the 1-based physical line number (<c>ms-&gt;line</c>).</summary>
    public uint LineNumber { get; }

    /// <summary>
    /// Renders the diagnostic the way upstream writes it to stderr: warnings as
    /// <c>file, line: Warning: message</c> (src/print.c:282-288), errors as
    /// <c>line N: message</c> (src/funcs.c:220-226).
    /// </summary>
    public override string ToString() => Severity == MagicDiagnosticSeverity.Warning
        ? $"{FileName}, {LineNumber}: Warning: {Message}"
        : $"line {LineNumber}: {Message}";
}
