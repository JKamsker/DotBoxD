namespace DotBoxD.Kernels.Model;

public static class CanonicalModuleHasher
{
    public const string CanonicalizerVersion = "dotboxd-canonicalizer-1";

    public static string Hash(SandboxModule module)
        => Hash(module, CancellationToken.None);

    internal static string Hash(SandboxModule module, CancellationToken cancellationToken)
    {
        using var writer = CanonicalTextWriter.ForHash(cancellationToken);
        Write(module, writer, cancellationToken);
        return writer.FinishHash();
    }

    public static string Serialize(SandboxModule module)
    {
        using var writer = CanonicalTextWriter.ForText(CancellationToken.None);
        Write(module, writer, CancellationToken.None);
        return writer.FinishText();
    }

    private static void Write(SandboxModule module, CanonicalTextWriter writer, CancellationToken cancellationToken)
    {
        ModuleSerializationGuard.ThrowIfMalformed(module, cancellationToken);

        var nodes = new CanonicalNodeEncoder(cancellationToken);
        writer.WriteLine("canonicalizer", CanonicalizerVersion);
        writer.WriteLine("module", module.Id, module.Version.ToString(), module.TargetSandboxVersion.ToString());

        WriteCapabilityRequests(writer, module.CapabilityRequests);
        WriteMetadata(writer, module.Metadata);
        WriteFunctions(writer, nodes, module.Functions);
    }

    private static void WriteCapabilityRequests(
        CanonicalTextWriter writer,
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
            writer.WriteLine("requires", ordered[i].Id, ordered[i].Reason ?? "");
        }
    }

    private static void WriteMetadata(
        CanonicalTextWriter writer,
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
            writer.WriteLine("metadata", ordered[i].Key, ordered[i].Value);
        }
    }

    private static void WriteFunctions(
        CanonicalTextWriter writer,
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

    private static void WriteFunction(CanonicalTextWriter writer, CanonicalNodeEncoder nodes, SandboxFunction function)
    {
        writer.WriteLine("fn", function.IsEntrypoint ? "entry" : "private", function.Id, nodes.Type(function.ReturnType));
        // Declared effects change the validation outcome, so they are part of module identity. The
        // record is emitted only when present, keeping hashes of modules without them unchanged.
        if (function.DeclaredEffects is { } declaredEffects)
        {
            writer.WriteLine("effects", ((long)declaredEffects).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        foreach (var parameter in function.Parameters)
        {
            writer.WriteLine("param", parameter.Name, nodes.Type(parameter.Type));
        }

        foreach (var statement in function.Body)
        {
            WriteStatement(writer, nodes, statement);
        }
    }

    private static void WriteStatement(CanonicalTextWriter writer, CanonicalNodeEncoder nodes, Statement statement)
    {
        nodes.EnterWalk();
        switch (statement)
        {
            case AssignmentStatement assignment:
                writer.WriteLine("set", assignment.Name, nodes.Expression(assignment.Value));
                break;
            case ReturnStatement ret:
                writer.WriteLine("return", nodes.Expression(ret.Value));
                break;
            case ExpressionStatement expr:
                writer.WriteLine("expr", nodes.Expression(expr.Value));
                break;
            case IfStatement branch:
                writer.WriteLine("if", nodes.Expression(branch.Condition));
                WriteStatements(writer, nodes, branch.Then);
                writer.WriteLine("else");
                WriteStatements(writer, nodes, branch.Else);
                writer.WriteLine("endif");
                break;
            case WhileStatement loop:
                writer.WriteLine("while", nodes.Expression(loop.Condition));
                WriteStatements(writer, nodes, loop.Body);
                writer.WriteLine("endwhile");
                break;
            case ForRangeStatement range:
                writer.WriteLine("for", range.LocalName, nodes.Expression(range.Start), nodes.Expression(range.End));
                WriteStatements(writer, nodes, range.Body);
                writer.WriteLine("endfor");
                break;
            case ContinueStatement:
                writer.WriteLine("continue");
                break;
            case BreakStatement:
                writer.WriteLine("break");
                break;
            default:
                throw new NotSupportedException(statement.GetType().Name);
        }
    }

    private static void WriteStatements(
        CanonicalTextWriter writer,
        CanonicalNodeEncoder nodes,
        IReadOnlyList<Statement> statements)
    {
        for (var i = 0; i < statements.Count; i++)
        {
            WriteStatement(writer, nodes, statements[i]);
        }
    }
}
