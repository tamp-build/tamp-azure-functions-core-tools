namespace Tamp.AzureFunctionsCoreTools.V4;

/// <summary>
/// Writes an option and its value so that func's option parser sees both.
/// </summary>
/// <remarks>
/// func takes every argument that starts with <c>-</c> as the name of an option, also where a value is expected.
/// The option before it is then left without a value, and func answers with the help text of the verb and exit
/// code 0, without an error message: the target looks green and nothing was done.
/// </remarks>
internal static class FuncOption
{
    /// <summary>Emit an option whose value never starts with a dash (a slot, a version, a URL).</summary>
    internal static void Add(List<string> args, string option, string? value)
    {
        if (string.IsNullOrEmpty(value)) return;
        if (value.StartsWith('-'))
            throw new InvalidOperationException(
                $"The value for func's {option} starts with a dash. func would read it as an option, print its help and exit with code 0 without doing anything.");
        args.Add(option);
        args.Add(value);
    }

    /// <summary>
    /// Emit an option whose value is a piece of another tool's command line and so may start with a dash.
    /// Such a value gets a leading space, which is func's own documented way to pass it.
    /// </summary>
    internal static void AddCommandLineText(List<string> args, string option, string? value, string alternative)
    {
        if (string.IsNullOrEmpty(value)) return;
        var text = value.StartsWith('-') ? " " + value : value;
        if (!IsReadAsOneValue(text))
            throw new InvalidOperationException(
                $"The value for func's {option} has a space inside double quotes, which func cannot read: it would print its help and exit with code 0 without doing anything. {alternative}");
        args.Add(option);
        args.Add(text);
    }

    /// <summary>
    /// func's parser (AccentedCommandLineParser 2.0.1, StringCommandLineOptionParser) puts double quotes around
    /// a value with a space, then rejects it if a space is left outside quotes. Quotes inside the value turn
    /// that around: the spaces between them count as outside.
    /// </summary>
    private static bool IsReadAsOneValue(string value)
    {
        var alreadyQuoted = value.StartsWith('"') && value.EndsWith('"');
        var quoted = !alreadyQuoted;
        foreach (var c in value)
        {
            if (c == '"') quoted = !quoted;
            else if (c == ' ' && !quoted) return false;
        }
        return true;
    }
}
