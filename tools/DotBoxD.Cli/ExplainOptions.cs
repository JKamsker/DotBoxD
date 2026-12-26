namespace DotBoxD.Cli;

internal sealed record ExplainOptions(string Path, IReadOnlyList<string> Grants)
{
    public static ExplainOptions Parse(IReadOnlyList<string> args)
    {
        if (args[0] != "explain")
        {
            throw new ArgumentException($"Unknown command '{args[0]}'. Run with --help.");
        }

        string? path = null;
        var grants = new List<string>();
        for (var index = 1; index < args.Count; index++)
        {
            switch (args[index])
            {
                case "--json":
                    break;
                case "--grant":
                    if (++index == args.Count || string.IsNullOrWhiteSpace(args[index]) || args[index].StartsWith('-'))
                    {
                        throw new ArgumentException("--grant needs a capability id.");
                    }

                    grants.Add(args[index]);
                    break;
                case var option when option.StartsWith('-'):
                    throw new ArgumentException($"Unknown option '{option}'. Run with --help.");
                default:
                    path = path is null
                        ? args[index]
                        : throw new ArgumentException("Supply exactly one input file.");
                    break;
            }
        }

        return new ExplainOptions(
            string.IsNullOrWhiteSpace(path) ? throw new ArgumentException("Supply a package or module JSON file.") : path,
            [.. grants.Distinct(StringComparer.Ordinal)]);
    }
}
