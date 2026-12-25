namespace DotBoxD.Kernels.Model;

public static class CanonicalModuleHasher
{
    public const string CanonicalizerVersion = "dotboxd-canonicalizer-1";

    public static string Hash(SandboxModule module)
        => Hash(module, CancellationToken.None);

    internal static string Hash(SandboxModule module, CancellationToken cancellationToken)
        => CanonicalEncoding.HashRecord(Serialize(module, cancellationToken));

    public static string Serialize(SandboxModule module)
        => Serialize(module, CancellationToken.None);

    private static string Serialize(SandboxModule module, CancellationToken cancellationToken)
    {
        ModuleSerializationGuard.ThrowIfMalformed(module, cancellationToken);

        var writer = new CanonicalWriter();
        var nodes = new CanonicalNodeEncoder(cancellationToken);
        writer.Write("canonicalizer", CanonicalizerVersion);
        writer.Write("module", module.Id, module.Version.ToString(), module.TargetSandboxVersion.ToString());

        WriteCapabilityRequests(writer, module.CapabilityRequests);
        WriteMetadata(writer, module.Metadata);
        WriteFunctions(writer, nodes, module.Functions);

        return writer.ToString();
    }

    private static void WriteCapabilityRequests(
        CanonicalWriter writer,
        IReadOnlyList<CapabilityRequest> requests)
    {
        if (requests.Count == 0)
        {
            return;
        }

        var ordered = requests.ToArray();
        Array.Sort(ordered, static (left, right) =>
        {
            var idComparison = string.Compare(left.Id, right.Id, StringComparison.Ordinal);
            return idComparison != 0
                ? idComparison
                : string.Compare(left.Reason ?? "", right.Reason ?? "", StringComparison.Ordinal);
        });
        for (var i = 0; i < ordered.Length; i++)
        {
            writer.Write("requires", ordered[i].Id, ordered[i].Reason ?? "");
        }
    }

    private static void WriteMetadata(
        CanonicalWriter writer,
        IReadOnlyDictionary<string, string> metadata)
    {
        if (metadata.Count == 0)
        {
            return;
        }

        var ordered = new KeyValuePair<string, string>[metadata.Count];
        var index = 0;
        foreach (var item in metadata)
        {
            ordered[index++] = item;
        }

        Array.Sort(ordered, static (left, right) => string.Compare(left.Key, right.Key, StringComparison.Ordinal));
        for (var i = 0; i < ordered.Length; i++)
        {
            writer.Write("metadata", ordered[i].Key, ordered[i].Value);
        }
    }

    private static void WriteFunctions(
        CanonicalWriter writer,
        CanonicalNodeEncoder nodes,
        IReadOnlyList<SandboxFunction> functions)
    {
        if (functions.Count == 0)
        {
            return;
        }

        var ordered = functions.ToArray();
        Array.Sort(ordered, static (left, right) => string.Compare(left.Id, right.Id, StringComparison.Ordinal));
        for (var i = 0; i < ordered.Length; i++)
        {
            WriteFunction(writer, nodes, ordered[i]);
        }
    }

    private static void WriteFunction(CanonicalWriter writer, CanonicalNodeEncoder nodes, SandboxFunction function)
    {
        writer.Write("fn", function.IsEntrypoint ? "entry" : "private", function.Id, nodes.Type(function.ReturnType));
        // Declared effects change the validation outcome, so they are part of module identity. The
        // record is emitted only when present, keeping hashes of modules without them unchanged.
        if (function.DeclaredEffects is { } declaredEffects)
        {
            writer.Write("effects", ((long)declaredEffects).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        foreach (var parameter in function.Parameters)
        {
            writer.Write("param", parameter.Name, nodes.Type(parameter.Type));
        }

        foreach (var statement in function.Body)
        {
            WriteStatement(writer, nodes, statement);
        }
    }

    private static void WriteStatement(CanonicalWriter writer, CanonicalNodeEncoder nodes, Statement statement)
    {
        nodes.EnterWalk();
        switch (statement)
        {
            case AssignmentStatement assignment:
                writer.Write("set", assignment.Name, nodes.Expression(assignment.Value));
                break;
            case ReturnStatement ret:
                writer.Write("return", nodes.Expression(ret.Value));
                break;
            case ExpressionStatement expr:
                writer.Write("expr", nodes.Expression(expr.Value));
                break;
            case IfStatement branch:
                writer.Write("if", nodes.Expression(branch.Condition));
                WriteStatements(writer, nodes, branch.Then);
                writer.Write("else");
                WriteStatements(writer, nodes, branch.Else);
                writer.Write("endif");
                break;
            case WhileStatement loop:
                writer.Write("while", nodes.Expression(loop.Condition));
                WriteStatements(writer, nodes, loop.Body);
                writer.Write("endwhile");
                break;
            case ForRangeStatement range:
                writer.Write("for", range.LocalName, nodes.Expression(range.Start), nodes.Expression(range.End));
                WriteStatements(writer, nodes, range.Body);
                writer.Write("endfor");
                break;
            case ContinueStatement:
                writer.Write("continue");
                break;
            case BreakStatement:
                writer.Write("break");
                break;
            default:
                throw new NotSupportedException(statement.GetType().Name);
        }
    }

    private static void WriteStatements(
        CanonicalWriter writer,
        CanonicalNodeEncoder nodes,
        IReadOnlyList<Statement> statements)
    {
        for (var i = 0; i < statements.Count; i++)
        {
            WriteStatement(writer, nodes, statements[i]);
        }
    }

    private sealed class CanonicalWriter
    {
        private readonly System.Text.StringBuilder _builder = new();

        public void Write(params string[] fields)
        {
            CanonicalEncoding.AppendRecord(_builder, fields);
            _builder.Append('\n');
        }

        public override string ToString() => _builder.ToString();
    }
}
