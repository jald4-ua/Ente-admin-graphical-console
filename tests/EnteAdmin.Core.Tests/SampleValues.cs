using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Tasks;

namespace EnteAdmin.Core.Tests;

/// <summary>Rellena los formularios con datos válidos pero incómodos: textos que parecen opciones, espacios y comillas.</summary>
internal static class SampleValues
{
    public static IEnumerable<(string Variant, TaskValues Values)> Variants(TaskDefinition task)
    {
        var required = Collect(task.Fields.Where(field => field.IsRequired));
        yield return ("mínimo", new TaskValues(required));
        foreach (var field in task.Fields.Where(field => !field.IsRequired))
        {
            foreach (var raw in RawValues(field))
            {
                var values = new Dictionary<string, string>(required);
                Add(values, field, raw);
                yield return ($"{field.Key}={raw}", new TaskValues(values));
            }
        }
    }

    public static TaskValues Required(TaskDefinition task) => new(Collect(task.Fields.Where(field => field.IsRequired)));

    public static IReadOnlyList<ResultRow> Rows(TaskDefinition task)
    {
        // Los ID de sesión llevan texto; los demás son números.
        var id = task.Id is "sessions" ? "th:-abc_1" : task.Id is "codes" ? "3f2a" : "1580559962386438";
        var json = $$"""{"id":"{{id}}","name":"-otra cuenta","email":"ana@example.com"}""";
        var row = new ResultRow(["-otra cuenta", "ana@example.com", "3", "photos"], CliResponseParser.ParseObject(json));
        return task.Actions.Any(action => action.Selection == SelectionNeed.Many) ? [row, row] : [row];
    }

    private static Dictionary<string, string> Collect(IEnumerable<FieldSpec> fields)
    {
        var values = new Dictionary<string, string>();
        foreach (var field in fields)
        {
            Add(values, field, RawValues(field).First());
        }

        return values;
    }

    private static void Add(Dictionary<string, string> values, FieldSpec field, string raw)
    {
        if (field.Kind == FieldKind.Toggle)
        {
            values[field.Key] = "true";
            return;
        }

        var (value, error) = field.Validate(raw, field.Units.Count > 0 ? field.Units[0] : null);
        if (error is not null)
        {
            throw new InvalidOperationException($"{field.Key}: {error}");
        }

        if (value is not null)
        {
            values[field.Key] = value;
        }
    }

    private static IEnumerable<string> RawValues(FieldSpec field) => field.Kind switch
    {
        FieldKind.Choice => field.Choices.Select(choice => choice.Value),
        FieldKind.Email => ["ana@example.com"],
        FieldKind.Number => [field.Minimum.ToString()],
        FieldKind.Size => ["1,5"],
        FieldKind.Date => ["31/12/2025"],
        FieldKind.Toggle => ["sí"],
        FieldKind.Lines => ["--all\nVerano \"2025\" & más"],
        FieldKind.Folder => [Path.Combine(Path.GetTempPath(), "carpeta con espacios")],
        FieldKind.SaveFile => [Path.Combine(Path.GetTempPath(), "-foto nueva.jpg")],
        _ => field.Key switch
        {
            "file" => ["1580559962386438"],
            "near" => ["40.4168,-3.7038"],
            "code" => ["ABCD1234"],
            "url" => ["https://paste.example/abc#clave"],
            "website" => ["example.com"],
            "country" => ["ES"],
            "alias" or "newName" => ["casa de Ana"],
            _ => ["--all Verano \"2025\""],
        },
    };
}
