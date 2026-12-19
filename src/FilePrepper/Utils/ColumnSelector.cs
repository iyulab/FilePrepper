using System.Text;
using System.Text.RegularExpressions;

namespace FilePrepper.Utils;

/// <summary>
/// Columns named by a list whose entries are names or patterns: <c>*</c> stands for any run of characters and <c>?</c> for one, case counts,
/// and <c>\*</c>, <c>\?</c> and <c>\\</c> are the characters themselves. An entry that is a column's name as written is that column, so a column
/// called <c>Smokes?</c> needs no escape.
/// </summary>
public static class ColumnSelector
{
    /// <summary>The columns the <paramref name="entries"/> name, each once: in the order of the entries, and those of a pattern in the order of <paramref name="columns"/>.</summary>
    public static IReadOnlyList<string> Select(IEnumerable<string> entries, IReadOnlyList<string> columns)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(columns);
        return [.. entries.SelectMany(entry => Matches(entry, columns)).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>The <paramref name="entries"/> that name none of the <paramref name="columns"/>, each once.</summary>
    public static IReadOnlyList<string> Unmatched(IEnumerable<string> entries, IReadOnlyList<string> columns)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(columns);
        return [.. entries.Distinct(StringComparer.Ordinal).Where(entry => !Matches(entry, columns).Any())];
    }

    /// <summary>Whether <paramref name="entry"/> holds a <c>*</c> or <c>?</c> that is not escaped, and so can name several columns.</summary>
    public static bool IsPattern(string entry) => Read(entry).IsPattern;

    private static IEnumerable<string> Matches(string entry, IReadOnlyList<string> columns)
    {
        if (columns.Contains(entry, StringComparer.Ordinal))
            return [entry];
        var (expression, _) = Read(entry);
        // Linear in the length of the name whatever the pattern holds (a*a*a*b).
        var pattern = new Regex(expression, RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.NonBacktracking);
        return columns.Where(column => pattern.IsMatch(column));
    }

    private static (string Expression, bool IsPattern) Read(string entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var expression = new StringBuilder(@"\A");
        var isPattern = false;
        for (var i = 0; i < entry.Length; i++)
        {
            var c = entry[i];
            if (c == '\\' && i + 1 < entry.Length && (entry[i + 1] is '*' or '?' or '\\'))
            {
                expression.Append(Regex.Escape(entry[++i].ToString()));
                continue;
            }

            isPattern |= c is '*' or '?';
            expression.Append(c switch { '*' => ".*", '?' => ".", _ => Regex.Escape(c.ToString()) });
        }

        return (expression.Append(@"\z").ToString(), isPattern);
    }
}
