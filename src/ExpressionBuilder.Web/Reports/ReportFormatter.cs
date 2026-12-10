namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.Buffers;
using System.Globalization;
using System.Text;

/// <summary>
/// Turns a report's cells into text: for a page, as the user's culture writes them; for a file, in forms that do not
/// depend on any culture.
/// </summary>
sealed class ReportFormatter(FilterBuilderLabels labels, CultureInfo culture)
{
    /// <summary>The most characters of text a page shows in a cell; the rest is cut.</summary>
    internal const int MaxPageText = 200;

    /// <summary>What a spreadsheet would start a formula with.</summary>
    static readonly SearchValues<char> FormulaStarts = SearchValues.Create(
        "=+-@\t\r"
    );

    static readonly SearchValues<char> NeedsQuotes = SearchValues.Create(
        ",\"\r\n"
    );

    internal IReadOnlyList<string> Page(
        IReadOnlyList<FieldSchema> columns,
        object?[] row
    )
    {
        var text = new string[columns.Count];

        for (var i = 0; i < text.Length; i++)
            text[i] = Page(columns[i], i < row.Length ? row[i] : null);

        return text;
    }

    string Page(FieldSchema column, object? value) =>
        value switch
        {
            null => "",
            bool b => b ? labels.Yes : labels.No,
            Enum e => Label(column, e),
            string s => s.Length <= MaxPageText ? s : s[..MaxPageText] + "…",
            DateTime d when column.Kind == FieldKind.Date => d.ToString(
                "d",
                culture
            ),
            DateTime d => d.ToString("g", culture),
            DateTimeOffset d => d.ToString("g", culture),
            DateOnly d => d.ToString("d", culture),
            TimeOnly t => t.ToString("t", culture),
            IFormattable f => f.ToString(null, culture),
            _ => value.ToString() ?? "",
        };

    /// <summary>A row of a CSV file, ending with CRLF (RFC 4180).</summary>
    internal static void Csv(
        StringBuilder line,
        IReadOnlyList<FieldSchema> columns,
        object?[] row
    )
    {
        for (var i = 0; i < columns.Count; i++)
        {
            if (i > 0)
                line.Append(',');

            var value = i < row.Length ? row[i] : null;

            switch (value)
            {
                case null:
                    break;
                case string s:
                    Text(line, s);
                    break;
                case Enum e:
                    Text(line, Label(columns[i], e));
                    break;
                case bool b:
                    line.Append(b ? "true" : "false");
                    break;
                case DateTime d when columns[i].Kind == FieldKind.Date:
                    line.Append(
                        d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    );
                    break;
                case DateTime d:
                    line.Append(
                        d.ToString(
                            "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK",
                            CultureInfo.InvariantCulture
                        )
                    );
                    break;
                case DateTimeOffset d:
                    line.Append(
                        d.ToString(
                            "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz",
                            CultureInfo.InvariantCulture
                        )
                    );
                    break;
                case DateOnly d:
                    line.Append(
                        d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    );
                    break;
                case TimeOnly t:
                    line.Append(
                        t.ToString(
                            "HH:mm:ss.FFFFFFF",
                            CultureInfo.InvariantCulture
                        )
                    );
                    break;
                case TimeSpan t:
                    line.Append(t.ToString("c", CultureInfo.InvariantCulture));
                    break;
                case double d:
                    line.Append(d.ToString("R", CultureInfo.InvariantCulture));
                    break;
                case float f:
                    line.Append(f.ToString("R", CultureInfo.InvariantCulture));
                    break;
                case IFormattable f:
                    // Numbers and Guids: nothing in them needs quoting, and a negative number stays a number
                    line.Append(f.ToString(null, CultureInfo.InvariantCulture));
                    break;
                default:
                    Text(line, value.ToString() ?? "");
                    break;
            }
        }

        line.Append("\r\n");
    }

    /// <summary>The headings of a CSV file: the columns' labels.</summary>
    internal static void CsvHeadings(
        StringBuilder line,
        IReadOnlyList<FieldSchema> columns
    )
    {
        for (var i = 0; i < columns.Count; i++)
        {
            if (i > 0)
                line.Append(',');

            Text(line, columns[i].Label);
        }

        line.Append("\r\n");
    }

    /// <summary>
    /// A text cell: kept from being read as a formula by a spreadsheet (it starts with <c>'</c> instead), then quoted
    /// if it holds a comma, a quote or a line break, with its quotes doubled.
    /// </summary>
    static void Text(StringBuilder line, string text)
    {
        var neutralised = text.Length > 0 && FormulaStarts.Contains(text[0]);
        var quoted = text.AsSpan().ContainsAny(NeedsQuotes);

        if (quoted)
            line.Append('"');

        if (neutralised)
            line.Append('\'');

        line.Append(quoted ? text.Replace("\"", "\"\"") : text);

        if (quoted)
            line.Append('"');
    }

    static string Label(FieldSchema column, Enum value)
    {
        var name = value.ToString();

        return column.Options?.FirstOrDefault(o => o.Value == name)?.Label
            ?? name;
    }
}
