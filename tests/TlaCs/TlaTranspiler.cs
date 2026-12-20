using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TlaCs;

/// <summary>A generated TLA+ module and its TLC config.</summary>
public sealed class TlaModule(string name, string tla, string cfg)
{
    public string Name { get; } = name;

    public string Tla { get; } = tla;

    public string Cfg { get; } = cfg;
}

public sealed class TranspileException(string message) : Exception(message);

/// <summary>
/// Syntax-only C# to TLA+ translation of [TlaModel] classes. Actions are symbolically executed:
/// assignments update an environment of TLA+ expressions over the unprimed state, guards become
/// conjuncts, if/else becomes IF-THEN-ELSE, and every variable ends as <c>v' = e</c> or UNCHANGED.
/// Unsupported constructs fail loudly with file:line rather than emitting a wrong spec.
/// </summary>
public static class TlaTranspiler
{
    public static List<TlaModule> TranspileFiles(IEnumerable<string> paths)
    {
        var sources = new List<(string Name, string Text)>();
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
            {
                foreach (var f in Directory.EnumerateFiles(p, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                {
                    sources.Add((Path.GetFileName(f), File.ReadAllText(f)));
                }
            }
            else
            {
                sources.Add((Path.GetFileName(p), File.ReadAllText(p)));
            }
        }

        return Transpile(sources);
    }

    public static List<TlaModule> Transpile(IEnumerable<(string Name, string Text)> sources)
    {
        var parse = new CSharpParseOptions(LanguageVersion.Preview);
        var trees = sources.Select(s => (s.Name, Tree: CSharpSyntaxTree.ParseText(s.Text, parse, s.Name))).ToList();
        foreach (var (name, tree) in trees)
        {
            var err = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
            if (err is not null)
            {
                throw new TranspileException($"{name}: C# parse error: {err}");
            }
        }

        var enums = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (_, tree) in trees)
        {
            foreach (var e in tree.GetRoot().DescendantNodes().OfType<EnumDeclarationSyntax>())
            {
                enums[e.Identifier.Text] = [.. e.Members.Select(m => m.Identifier.Text)];
            }
        }

        var modules = new List<TlaModule>();
        foreach (var (name, tree) in trees)
        {
            foreach (var type in tree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                var attr = FindAttribute(type.AttributeLists, "TlaModel");
                if (attr is null)
                {
                    continue;
                }

                var moduleName = attr.ArgumentList?.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax lit
                    ? lit.Token.ValueText
                    : type.Identifier.Text;
                modules.Add(new ModuleBuilder(name, moduleName, type, enums).Build());
            }
        }

        return [.. modules.OrderBy(m => m.Name, StringComparer.Ordinal)];
    }

    /// <summary>Writes (or, with <paramref name="verify"/>, compares) Name.tla/Name.cfg; returns mismatch descriptions.</summary>
    public static List<string> WriteOrVerify(IEnumerable<TlaModule> modules, string outDir, bool verify)
    {
        var problems = new List<string>();
        if (!verify)
        {
            Directory.CreateDirectory(outDir);
        }

        foreach (var m in modules)
        {
            foreach (var (file, content) in new[] { (m.Name + ".tla", m.Tla), (m.Name + ".cfg", m.Cfg) })
            {
                var path = Path.Combine(outDir, file);
                if (!verify)
                {
                    File.WriteAllText(path, content);
                    continue;
                }

                if (!File.Exists(path))
                {
                    problems.Add($"{path}: missing (run transpile without --verify-spec)");
                    continue;
                }

                var existing = File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);
                if (existing != content)
                {
                    problems.Add($"{path}: differs from generated output at line {FirstDiffLine(existing, content)}");
                }
            }
        }

        return problems;
    }

    private static int FirstDiffLine(string a, string b)
    {
        var la = a.Split('\n');
        var lb = b.Split('\n');
        for (int i = 0; i < Math.Max(la.Length, lb.Length); i++)
        {
            if (i >= la.Length || i >= lb.Length || la[i] != lb[i])
            {
                return i + 1;
            }
        }

        return 0;
    }

    internal static AttributeSyntax? FindAttribute(SyntaxList<AttributeListSyntax> lists, string name)
    {
        foreach (var list in lists)
        {
            foreach (var a in list.Attributes)
            {
                var n = a.Name switch
                {
                    QualifiedNameSyntax q => q.Right.Identifier.Text,
                    IdentifierNameSyntax i => i.Identifier.Text,
                    _ => a.Name.ToString(),
                };
                if (n == name || n == name + "Attribute")
                {
                    return a;
                }
            }
        }

        return null;
    }
}

internal enum TKind
{
    Unknown,
    Int,
    Bool,
    Str,
    Set,
    Seq,
    Map,
}

internal sealed record TType(TKind Kind, TType? Elem = null, TType? Key = null, string? Enum = null)
{
    public static readonly TType Unknown = new(TKind.Unknown);
    public static readonly TType Int = new(TKind.Int);
    public static readonly TType Bool = new(TKind.Bool);
    public static readonly TType Str = new(TKind.Str);
}

/// <summary>A translated expression. Atomic expressions never need parentheses.</summary>
internal readonly record struct Tx(string Text, TType Type, bool Atomic, string? Neg = null)
{
    public string P => Atomic ? Text : "(" + Text + ")";
}

/// <summary>Iteration view of a collection: bound variable ranges over Domain, element is Elem(bound).</summary>
internal readonly record struct Iter(string Domain, Func<string, string> Elem, TType ElemType, bool BindsElement, string BoundHint);

internal sealed class ExecState
{
    public Dictionary<string, Tx> Vars = new(StringComparer.Ordinal);
    public Dictionary<string, Tx> Locals = new(StringComparer.Ordinal);
    public List<string> Guards = [];

    public ExecState Fork() => new()
    {
        Vars = new(Vars, StringComparer.Ordinal),
        Locals = new(Locals, StringComparer.Ordinal),
        Guards = [],
    };
}

internal sealed class ModuleBuilder
{
    private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
    {
        "ASSUME", "ASSUMPTION", "AXIOM", "BOOLEAN", "CASE", "CHOOSE", "CONSTANT", "CONSTANTS", "DOMAIN", "ELSE",
        "ENABLED", "EXCEPT", "EXTENDS", "FALSE", "IF", "IN", "INSTANCE", "LET", "LOCAL", "MODULE", "OTHER", "SF_",
        "STRING", "SUBSET", "THEN", "THEOREM", "TRUE", "UNCHANGED", "UNION", "VARIABLE", "VARIABLES", "WF_", "WITH",
        "Init", "Next", "Spec", "vars", "Len", "Append", "Tail", "Head", "Cardinality", "Seq", "SubSeq", "Nat", "Int",
    };

    private readonly string fileName;
    private readonly string moduleName;
    private readonly TypeDeclarationSyntax type;
    private readonly Dictionary<string, List<string>> enums;
    private readonly List<(string CsName, string Tla, TType Type, ExpressionSyntax? Init)> stateVars = [];
    private readonly Dictionary<string, (string Tla, TType Type)> constants = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MethodDeclarationSyntax> helpers = new(StringComparer.Ordinal);
    private readonly HashSet<string> usedNames = new(StringComparer.Ordinal);
    private readonly HashSet<string> activeBound = new(StringComparer.Ordinal);
    private readonly Stack<string> inlining = new();

    public ModuleBuilder(string fileName, string moduleName, TypeDeclarationSyntax type, Dictionary<string, List<string>> enums)
    {
        this.fileName = fileName;
        this.moduleName = moduleName;
        this.type = type;
        this.enums = enums;
    }

    private TranspileException Error(SyntaxNode node, string message)
    {
        var line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        return new TranspileException($"{fileName}:{line}: {moduleName}: {message}: `{Shorten(node.ToString())}`");
    }

    private static string Shorten(string s)
    {
        s = string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return s.Length > 120 ? s[..117] + "..." : s;
    }

    private static string Id(string name) => Reserved.Contains(name) ? name + "_" : name;

    public TlaModule Build()
    {
        CollectMembers();
        var sb = new StringBuilder();
        var dashes = new string('-', Math.Max(4, (72 - moduleName.Length - 8) / 2));
        sb.Append(dashes).Append(" MODULE ").Append(moduleName).Append(' ').Append(dashes).Append('\n');
        sb.Append("\\* Generated by TlaCs from ").Append(fileName).Append(". Do not edit: regenerate with\n");
        sb.Append("\\*   TlaCs transpile --source ").Append(fileName).Append(" --out <dir>\n");
        sb.Append("EXTENDS Integers, Sequences, FiniteSets, TLC\n\n");

        foreach (var (name, c) in constants)
        {
            sb.Append(c.Tla).Append(" == ").Append(ConstantValue(name)).Append('\n');
        }

        if (constants.Count > 0)
        {
            sb.Append('\n');
        }

        var varNames = stateVars.Select(v => v.Tla).ToList();
        sb.Append("VARIABLES ").Append(string.Join(", ", varNames)).Append("\n\n");
        sb.Append("vars == <<").Append(string.Join(", ", varNames)).Append(">>\n\n");

        // Init
        var inits = Methods("TlaInit").ToList();
        if (inits.Count == 0)
        {
            throw Error(type, "no [TlaInit] method");
        }

        if (inits.Count == 1)
        {
            sb.Append(InitOperator("Init", inits[0])).Append('\n');
        }
        else
        {
            foreach (var m in inits)
            {
                sb.Append(InitOperator("Init_" + m.Identifier.Text, m)).Append('\n');
            }

            sb.Append("Init ==\n");
            foreach (var m in inits)
            {
                sb.Append("    \\/ Init_").Append(m.Identifier.Text).Append('\n');
            }

            sb.Append('\n');
        }

        // Actions
        var actions = Methods("TlaAction").ToList();
        if (actions.Count == 0)
        {
            throw Error(type, "no [TlaAction] methods");
        }

        var nextDisjuncts = new List<string>();
        var fairness = new List<string>();
        foreach (var m in actions)
        {
            var (op, quantified, domains) = ActionOperator(m);
            sb.Append(op).Append('\n');
            nextDisjuncts.Add(quantified);
            var fair = TlaTranspiler.FindAttribute(m.AttributeLists, "TlaFair");
            if (fair is not null)
            {
                fairness.Add(Fairness(m, fair, domains));
            }
        }

        sb.Append("Next ==\n");
        foreach (var d in nextDisjuncts)
        {
            sb.Append("    \\/ ").Append(d).Append('\n');
        }

        sb.Append('\n');
        sb.Append("Spec == Init /\\ [][Next]_vars");
        foreach (var f in fairness)
        {
            sb.Append("\n        /\\ ").Append(f);
        }

        sb.Append("\n\n");

        // Invariants, step invariants, properties.
        var invariantNames = new List<string>();
        var propertyNames = new List<string>();
        foreach (var member in type.Members)
        {
            if (TlaTranspiler.FindAttribute(member.AttributeLists, "TlaInvariant") is not null)
            {
                var (name, body) = Invariant(member);
                sb.Append(name).Append(" == ").Append(body).Append("\n\n");
                invariantNames.Add(name);
            }
            else if (member is MethodDeclarationSyntax sm && TlaTranspiler.FindAttribute(sm.AttributeLists, "TlaStepInvariant") is not null)
            {
                var name = Id(sm.Identifier.Text);
                sb.Append(name).Append("_Step == ").Append(StepInvariant(sm)).Append('\n');
                sb.Append(name).Append(" == [][").Append(name).Append("_Step]_vars\n\n");
                propertyNames.Add(name);
            }
            else if (TlaTranspiler.FindAttribute(member.AttributeLists, "TlaProperty") is not null)
            {
                var (name, body) = Property(member);
                sb.Append(name).Append(" == ").Append(body).Append("\n\n");
                propertyNames.Add(name);
            }
        }

        sb.Append(new string('=', 77)).Append('\n');
        var text = sb.ToString();
        if (text.Contains("@values:", StringComparison.Ordinal) || text.Contains("@model", StringComparison.Ordinal))
        {
            throw Error(type, "a dictionary .Values view or a model reference was used outside Any/All/Count/Contains/ToHashSet");
        }

        var cfg = new StringBuilder();
        cfg.Append("\\* Generated by TlaCs from ").Append(fileName).Append(". Do not edit.\n");
        cfg.Append("SPECIFICATION Spec\n");
        if (invariantNames.Count > 0)
        {
            cfg.Append("INVARIANT\n");
            foreach (var n in invariantNames)
            {
                cfg.Append("    ").Append(n).Append('\n');
            }
        }

        if (propertyNames.Count > 0)
        {
            cfg.Append("PROPERTY\n");
            foreach (var n in propertyNames)
            {
                cfg.Append("    ").Append(n).Append('\n');
            }
        }

        return new TlaModule(moduleName, text, cfg.ToString());
    }

    private IEnumerable<MethodDeclarationSyntax> Methods(string attribute) =>
        type.Members.OfType<MethodDeclarationSyntax>().Where(m => TlaTranspiler.FindAttribute(m.AttributeLists, attribute) is not null);

    private void CollectMembers()
    {
        foreach (var member in type.Members)
        {
            switch (member)
            {
                case FieldDeclarationSyntax f:
                {
                    var t = TypeOf(f.Declaration.Type);
                    bool isState = TlaTranspiler.FindAttribute(f.AttributeLists, "TlaState") is not null;
                    bool isConst = f.Modifiers.Any(SyntaxKind.ConstKeyword) ||
                        (f.Modifiers.Any(SyntaxKind.StaticKeyword) && f.Modifiers.Any(SyntaxKind.ReadOnlyKeyword));
                    foreach (var v in f.Declaration.Variables)
                    {
                        if (isState)
                        {
                            stateVars.Add((v.Identifier.Text, Id(v.Identifier.Text), t, v.Initializer?.Value));
                        }
                        else if (isConst && v.Initializer is not null && t.Kind != TKind.Unknown)
                        {
                            constants[v.Identifier.Text] = (Id(v.Identifier.Text), t);
                            constantInits[v.Identifier.Text] = v.Initializer.Value;
                        }
                    }

                    break;
                }

                case PropertyDeclarationSyntax p when TlaTranspiler.FindAttribute(p.AttributeLists, "TlaState") is not null:
                    stateVars.Add((p.Identifier.Text, Id(p.Identifier.Text), TypeOf(p.Type), p.Initializer?.Value));
                    break;
                case MethodDeclarationSyntax m when m.AttributeLists.Count == 0:
                    helpers[m.Identifier.Text] = m;
                    break;
            }
        }

        if (stateVars.Count == 0)
        {
            throw Error(type, "no [TlaState] members");
        }

        // Same canonical order as the runtime checker.
        stateVars.Sort((a, b) => string.CompareOrdinal(a.CsName, b.CsName));
        foreach (var v in stateVars)
        {
            usedNames.Add(v.Tla);
        }

        foreach (var c in constants.Values)
        {
            usedNames.Add(c.Tla);
        }
    }

    private readonly Dictionary<string, ExpressionSyntax> constantInits = new(StringComparer.Ordinal);

    private string ConstantValue(string name) => Expr(constantInits[name], new ExecState(), constants[name].Type).Text;

    private TType TypeOf(TypeSyntax t)
    {
        switch (t)
        {
            case PredefinedTypeSyntax p:
                return p.Keyword.Kind() switch
                {
                    SyntaxKind.IntKeyword or SyntaxKind.LongKeyword or SyntaxKind.ShortKeyword or SyntaxKind.ByteKeyword or
                    SyntaxKind.UIntKeyword or SyntaxKind.ULongKeyword or SyntaxKind.UShortKeyword or SyntaxKind.SByteKeyword => TType.Int,
                    SyntaxKind.BoolKeyword => TType.Bool,
                    SyntaxKind.StringKeyword or SyntaxKind.CharKeyword => TType.Str,
                    _ => TType.Unknown,
                };
            case NullableTypeSyntax n:
                return TypeOf(n.ElementType);
            case ArrayTypeSyntax a:
                return new TType(TKind.Seq, TypeOf(a.ElementType));
            case QualifiedNameSyntax q:
                return TypeOf(q.Right);
            case IdentifierNameSyntax i:
                return enums.ContainsKey(i.Identifier.Text) ? new TType(TKind.Str, Enum: i.Identifier.Text) : TType.Unknown;
            case GenericNameSyntax g:
            {
                var args = g.TypeArgumentList.Arguments.Select(TypeOf).ToArray();
                return g.Identifier.Text switch
                {
                    "HashSet" or "ISet" or "SortedSet" or "IReadOnlySet" or "ImmutableHashSet" or "ImmutableSortedSet" => new TType(TKind.Set, args[0]),
                    "List" or "IList" or "IReadOnlyList" or "ImmutableList" or "ImmutableArray" or "Queue" => new TType(TKind.Seq, args[0]),
                    "Dictionary" or "IDictionary" or "IReadOnlyDictionary" or "SortedDictionary" or "ImmutableDictionary" when args.Length == 2 =>
                        new TType(TKind.Map, args[1], args[0]),
                    _ => TType.Unknown,
                };
            }

            default:
                return TType.Unknown;
        }
    }

    // ---------------------------------------------------------------- domains

    private List<(string Name, string Domain)> Domains(MethodDeclarationSyntax m)
    {
        var list = new List<(string, string)>();
        foreach (var p in m.ParameterList.Parameters)
        {
            var name = Id(p.Identifier.Text);
            string domain;
            var pt = p.Type is null ? TType.Unknown : TypeOf(p.Type);
            if (TlaTranspiler.FindAttribute(p.AttributeLists, "TlaDomain") is { } d)
            {
                var vals = d.ArgumentList?.Arguments.Select(a => Expr(a.Expression, new ExecState(), pt).Text) ?? [];
                domain = "{" + string.Join(", ", vals) + "}";
            }
            else if (TlaTranspiler.FindAttribute(p.AttributeLists, "TlaRange") is { } r && r.ArgumentList?.Arguments.Count == 2)
            {
                domain = Expr(r.ArgumentList.Arguments[0].Expression, new ExecState(), TType.Int).Text + ".." +
                         Expr(r.ArgumentList.Arguments[1].Expression, new ExecState(), TType.Int).Text;
            }
            else if (TlaTranspiler.FindAttribute(p.AttributeLists, "TlaDomainFrom") is { } from &&
                     from.ArgumentList?.Arguments.FirstOrDefault()?.Expression is { } fromExpr)
            {
                var memberName = fromExpr is LiteralExpressionSyntax l ? l.Token.ValueText
                    : fromExpr is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "nameof" } } nameOf ? nameOf.ArgumentList.Arguments[0].ToString()
                    : throw Error(fromExpr, "[TlaDomainFrom] needs a string literal or nameof");
                var init = FindStaticInitializer(memberName) ?? throw Error(from, $"cannot find a static initializer for '{memberName}'");
                domain = ToSet(Expr(init, new ExecState(), new TType(TKind.Set, pt)), init);
            }
            else if (pt.Kind == TKind.Bool)
            {
                domain = "BOOLEAN";
            }
            else if (pt.Enum is not null)
            {
                domain = "{" + string.Join(", ", enums[pt.Enum].Select(CVal.Quote)) + "}";
            }
            else
            {
                throw Error(p, "parameter needs [TlaDomain], [TlaRange] or [TlaDomainFrom]");
            }

            list.Add((name, domain));
        }

        return list;
    }

    private ExpressionSyntax? FindStaticInitializer(string name)
    {
        foreach (var member in type.Members)
        {
            if (member is FieldDeclarationSyntax f)
            {
                var v = f.Declaration.Variables.FirstOrDefault(x => x.Identifier.Text == name);
                if (v?.Initializer is not null)
                {
                    return v.Initializer.Value;
                }
            }
            else if (member is PropertyDeclarationSyntax p && p.Identifier.Text == name)
            {
                return p.ExpressionBody?.Expression ?? p.Initializer?.Value;
            }
        }

        return null;
    }

    private string ToSet(Tx tx, SyntaxNode node) => tx.Type.Kind switch
    {
        TKind.Set => tx.Text,
        TKind.Seq => $"{{{tx.P}[i] : i \\in DOMAIN {tx.P}}}",
        _ => throw Error(node, "expected a collection"),
    };

    private static string Quantifier(List<(string Name, string Domain)> domains) =>
        string.Join(", ", domains.Select(d => d.Name + " \\in " + d.Domain));

    // ---------------------------------------------------------------- init & actions

    private ExecState FreshState(bool initial)
    {
        var st = new ExecState();
        foreach (var v in stateVars)
        {
            if (!initial)
            {
                st.Vars[v.CsName] = new Tx(v.Tla, v.Type, true);
                continue;
            }

            st.Vars[v.CsName] = v.Init is not null
                ? Expr(v.Init, new ExecState(), v.Type)
                : DefaultValue(v.Type) is { } dv ? new Tx(dv, v.Type, true) : new Tx("", v.Type, true);
        }

        return st;
    }

    private static string? DefaultValue(TType t) => t.Kind switch
    {
        TKind.Int => "0",
        TKind.Bool => "FALSE",
        TKind.Str when t.Enum is null => "\"\"",
        TKind.Set => "{}",
        TKind.Seq or TKind.Map => "<<>>",
        _ => null,
    };

    private void BindParams(MethodDeclarationSyntax m, ExecState st)
    {
        foreach (var p in m.ParameterList.Parameters)
        {
            st.Locals[p.Identifier.Text] = new Tx(Id(p.Identifier.Text), p.Type is null ? TType.Unknown : TypeOf(p.Type), true);
            usedNames.Add(Id(p.Identifier.Text));
        }
    }

    private string InitOperator(string opName, MethodDeclarationSyntax m)
    {
        if (m.Modifiers.Any(SyntaxKind.StaticKeyword))
        {
            throw Error(m, "static [TlaInit] methods are not transpilable; use an instance method that assigns the state");
        }

        var st = FreshState(initial: true);
        BindParams(m, st);
        var outcome = Exec(BodyStatements(m), st, m);
        var domains = Domains(m);
        var conj = new List<string>();
        if (outcome is null)
        {
            conj.Add("FALSE");
        }
        else
        {
            conj.AddRange(outcome.Guards);
            foreach (var v in stateVars)
            {
                var val = outcome.Vars[v.CsName];
                if (val.Text.Length == 0)
                {
                    throw Error(m, $"state field '{v.CsName}' has no initial value (assign it in Init or give it an initializer)");
                }

                conj.Add($"{v.Tla} = {val.Text}");
            }
        }

        var sb = new StringBuilder();
        sb.Append(opName).Append(" ==\n");
        var indent = "    ";
        if (domains.Count > 0)
        {
            sb.Append("    \\E ").Append(Quantifier(domains)).Append(" :\n");
            indent = "        ";
        }

        foreach (var c in conj)
        {
            sb.Append(indent).Append("/\\ ").Append(c).Append('\n');
        }

        return sb.ToString();
    }

    private (string Op, string Quantified, List<(string Name, string Domain)> Domains) ActionOperator(MethodDeclarationSyntax m)
    {
        var name = Id(m.Identifier.Text);
        var st = FreshState(initial: false);
        BindParams(m, st);
        var outcome = Exec(BodyStatements(m), st, m);
        var domains = Domains(m);
        var head = domains.Count == 0 ? name : name + "(" + string.Join(", ", domains.Select(d => d.Name)) + ")";
        var sb = new StringBuilder();
        sb.Append(head).Append(" ==\n");
        if (outcome is null)
        {
            sb.Append("    /\\ FALSE\n    /\\ UNCHANGED vars\n");
        }
        else
        {
            foreach (var g in outcome.Guards)
            {
                sb.Append("    /\\ ").Append(g).Append('\n');
            }

            var unchanged = new List<string>();
            foreach (var v in stateVars)
            {
                var val = outcome.Vars[v.CsName];
                if (val.Text == v.Tla)
                {
                    unchanged.Add(v.Tla);
                }
                else
                {
                    sb.Append("    /\\ ").Append(v.Tla).Append("' = ").Append(val.Text).Append('\n');
                }
            }

            if (unchanged.Count == stateVars.Count)
            {
                sb.Append("    /\\ UNCHANGED vars\n");
            }
            else if (unchanged.Count > 0)
            {
                sb.Append("    /\\ UNCHANGED <<").Append(string.Join(", ", unchanged)).Append(">>\n");
            }
        }

        var quantified = domains.Count == 0 ? head : $"\\E {Quantifier(domains)} : {head}";
        return (sb.ToString(), quantified, domains);
    }

    private string Fairness(MethodDeclarationSyntax m, AttributeSyntax fair, List<(string Name, string Domain)> domains)
    {
        bool strong = fair.ArgumentList?.Arguments.Any(a => a.NameEquals is null && a.Expression.ToString().EndsWith("Strong", StringComparison.Ordinal)) ?? false;
        bool perArg = fair.ArgumentList?.Arguments.Any(a => a.NameEquals?.Name.Identifier.Text == "PerArgument" && a.Expression.ToString() == "true") ?? false;
        var wf = strong ? "SF_vars" : "WF_vars";
        var name = Id(m.Identifier.Text);
        if (domains.Count == 0)
        {
            return $"{wf}({name})";
        }

        var call = name + "(" + string.Join(", ", domains.Select(d => d.Name)) + ")";
        return perArg
            ? $"(\\A {Quantifier(domains)} : {wf}({call}))"
            : $"{wf}(\\E {Quantifier(domains)} : {call})";
    }

    private static IReadOnlyList<StatementSyntax> BodyStatements(BaseMethodDeclarationSyntax m)
    {
        if (m.Body is not null)
        {
            return m.Body.Statements;
        }

        if (m.ExpressionBody is not null)
        {
            return [SyntaxFactory.ExpressionStatement(m.ExpressionBody.Expression)];
        }

        return [];
    }

    private static IReadOnlyList<StatementSyntax> Flatten(StatementSyntax s) => s is BlockSyntax b ? b.Statements : [s];

    /// <summary>Symbolically executes statements; null means "disabled on every path" (return false).</summary>
    private ExecState? Exec(IReadOnlyList<StatementSyntax> stmts, ExecState st, SyntaxNode owner)
    {
        for (int i = 0; i < stmts.Count; i++)
        {
            var s = stmts[i];
            switch (s)
            {
                case BlockSyntax b:
                {
                    var merged = b.Statements.Concat(stmts.Skip(i + 1)).ToList();
                    return Exec(merged, st, owner);
                }

                case EmptyStatementSyntax:
                    continue;
                case LocalDeclarationStatementSyntax local:
                    foreach (var v in local.Declaration.Variables)
                    {
                        if (v.Initializer is null)
                        {
                            throw Error(local, "local variables need an initializer");
                        }

                        var declared = local.Declaration.Type.IsVar ? null : TypeOf(local.Declaration.Type);
                        st.Locals[v.Identifier.Text] = Expr(v.Initializer.Value, st, declared);
                    }

                    continue;
                case ReturnStatementSyntax ret:
                    if (ret.Expression is null || ret.Expression.IsKind(SyntaxKind.TrueLiteralExpression))
                    {
                        return st;
                    }

                    if (ret.Expression.IsKind(SyntaxKind.FalseLiteralExpression))
                    {
                        return null;
                    }

                    st.Guards.Add(Expr(ret.Expression, st, TType.Bool).Text);
                    return st;
                case IfStatementSyntax ifs:
                {
                    var cond = Expr(ifs.Condition, st, TType.Bool);
                    var rest = stmts.Skip(i + 1).ToList();
                    var thenList = Flatten(ifs.Statement).Concat(rest).ToList();
                    var elseList = (ifs.Else is null ? [] : Flatten(ifs.Else.Statement)).Concat(rest).ToList();
                    var thenOut = Exec(thenList, st.Fork(), owner);
                    var elseOut = Exec(elseList, st.Fork(), owner);
                    if (thenOut is null && elseOut is null)
                    {
                        return null;
                    }

                    if (thenOut is null)
                    {
                        st.Guards.Add(Not(cond));
                        st.Guards.AddRange(elseOut!.Guards);
                        st.Vars = elseOut.Vars;
                        st.Locals = elseOut.Locals;
                        return st;
                    }

                    if (elseOut is null)
                    {
                        st.Guards.Add(cond.Text);
                        st.Guards.AddRange(thenOut.Guards);
                        st.Vars = thenOut.Vars;
                        st.Locals = thenOut.Locals;
                        return st;
                    }

                    if (thenOut.Guards.Count > 0 || elseOut.Guards.Count > 0)
                    {
                        var g1 = thenOut.Guards.Count == 0 ? "TRUE" : string.Join(" /\\ ", thenOut.Guards.Select(Paren));
                        var g2 = elseOut.Guards.Count == 0 ? "TRUE" : string.Join(" /\\ ", elseOut.Guards.Select(Paren));
                        st.Guards.Add($"IF {cond.Text} THEN {g1} ELSE {g2}");
                    }

                    foreach (var key in st.Vars.Keys.ToList())
                    {
                        var a = thenOut.Vars[key];
                        var b = elseOut.Vars[key];
                        st.Vars[key] = a.Text == b.Text ? a : new Tx($"IF {cond.Text} THEN {a.Text} ELSE {b.Text}", a.Type, false);
                    }

                    return st;
                }

                case ExpressionStatementSyntax es:
                    ExecExpression(es.Expression, st);
                    continue;
                default:
                    throw Error(s, "unsupported statement (use assignments, if/else, return true/false, Tla.Guard, locals)");
            }
        }

        return st;
    }

    private static string Paren(string s) => s.StartsWith('(') && s.EndsWith(')') ? s : "(" + s + ")";

    private static string Not(Tx cond) => cond.Neg ?? "~" + cond.P;

    private static Tx NotTx(Tx cond) => new(Not(cond), TType.Bool, false, cond.Text);

    private void ExecExpression(ExpressionSyntax e, ExecState st)
    {
        switch (e)
        {
            case InvocationExpressionSyntax inv when IsTlaGuard(inv):
                st.Guards.Add(Expr(inv.ArgumentList.Arguments[0].Expression, st, TType.Bool).Text);
                return;
            case AssignmentExpressionSyntax asg:
                Assign(asg.Left, asg.Kind(), asg.Right, st, asg);
                return;
            case PostfixUnaryExpressionSyntax post when post.IsKind(SyntaxKind.PostIncrementExpression) || post.IsKind(SyntaxKind.PostDecrementExpression):
                Increment(post.Operand, post.IsKind(SyntaxKind.PostIncrementExpression), st, post);
                return;
            case PrefixUnaryExpressionSyntax pre when pre.IsKind(SyntaxKind.PreIncrementExpression) || pre.IsKind(SyntaxKind.PreDecrementExpression):
                Increment(pre.Operand, pre.IsKind(SyntaxKind.PreIncrementExpression), st, pre);
                return;
            case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax ma } call:
                Mutate(ma, call, st);
                return;
            default:
                throw Error(e, "unsupported expression statement");
        }
    }

    private static bool IsTlaGuard(InvocationExpressionSyntax inv) =>
        inv.Expression is MemberAccessExpressionSyntax { Name.Identifier.Text: "Guard", Expression: IdentifierNameSyntax { Identifier.Text: "Tla" } }
        && inv.ArgumentList.Arguments.Count == 1;

    private void Increment(ExpressionSyntax target, bool up, ExecState st, SyntaxNode node)
    {
        var one = SyntaxFactory.LiteralExpression(SyntaxKind.NumericLiteralExpression, SyntaxFactory.Literal(1));
        Assign(target, up ? SyntaxKind.AddAssignmentExpression : SyntaxKind.SubtractAssignmentExpression, one, st, node);
    }

    /// <summary>Resolves an assignment target to a state field name or local name.</summary>
    private (string Name, bool IsState)? Target(ExpressionSyntax e, ExecState st)
    {
        string? name = e switch
        {
            IdentifierNameSyntax id => id.Identifier.Text,
            MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } ma => ma.Name.Identifier.Text,
            _ => null,
        };
        if (name is null)
        {
            return null;
        }

        if (st.Locals.ContainsKey(name))
        {
            return (name, false);
        }

        return st.Vars.ContainsKey(name) ? (name, true) : null;
    }

    private Tx Get(ExecState st, (string Name, bool IsState) t) => t.IsState ? st.Vars[t.Name] : st.Locals[t.Name];

    private void Set(ExecState st, (string Name, bool IsState) t, Tx v)
    {
        if (t.IsState)
        {
            st.Vars[t.Name] = v;
        }
        else
        {
            st.Locals[t.Name] = v;
        }
    }

    private void Assign(ExpressionSyntax left, SyntaxKind kind, ExpressionSyntax right, ExecState st, SyntaxNode node)
    {
        if (Target(left, st) is { } t)
        {
            var cur = Get(st, t);
            var rhs = Expr(right, st, cur.Type);
            Set(st, t, Combine(kind, cur, rhs, node));
            return;
        }

        if (left is ElementAccessExpressionSyntax ea && Target(ea.Expression, st) is { } ct)
        {
            var coll = Get(st, ct);
            var key = Expr(ea.ArgumentList.Arguments[0].Expression, st, coll.Type.Key ?? TType.Int);
            switch (coll.Type.Kind)
            {
                case TKind.Map:
                {
                    var curVal = new Tx($"{coll.P}[{key.Text}]", coll.Type.Elem ?? TType.Unknown, true);
                    var rhs = Combine(kind, curVal, Expr(right, st, coll.Type.Elem), node);
                    Set(st, ct, new Tx($"({key.P} :> {rhs.P}) @@ {coll.P}", coll.Type, false));
                    return;
                }

                case TKind.Seq:
                {
                    var idx = Plus1(key);
                    var curVal = new Tx($"{coll.P}[{idx}]", coll.Type.Elem ?? TType.Unknown, true);
                    var rhs = Combine(kind, curVal, Expr(right, st, coll.Type.Elem), node);
                    Set(st, ct, new Tx($"[{coll.Text} EXCEPT ![{idx}] = {rhs.Text}]", coll.Type, true));
                    return;
                }
            }
        }

        throw Error(node, "unsupported assignment target (state field, local, map[key] or list[index])");
    }

    private Tx Combine(SyntaxKind kind, Tx cur, Tx rhs, SyntaxNode node) => kind switch
    {
        SyntaxKind.SimpleAssignmentExpression => rhs,
        SyntaxKind.AddAssignmentExpression => new Tx($"{cur.P} + {rhs.P}", TType.Int, false),
        SyntaxKind.SubtractAssignmentExpression => new Tx($"{cur.P} - {rhs.P}", TType.Int, false),
        SyntaxKind.MultiplyAssignmentExpression => new Tx($"{cur.P} * {rhs.P}", TType.Int, false),
        SyntaxKind.OrAssignmentExpression => new Tx($"{cur.P} \\/ {rhs.P}", TType.Bool, false),
        SyntaxKind.AndAssignmentExpression => new Tx($"{cur.P} /\\ {rhs.P}", TType.Bool, false),
        _ => throw Error(node, "unsupported compound assignment"),
    };

    private static string Plus1(Tx index) =>
        int.TryParse(index.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? (n + 1).ToString(CultureInfo.InvariantCulture) : index.P + " + 1";

    private void Mutate(MemberAccessExpressionSyntax ma, InvocationExpressionSyntax call, ExecState st)
    {
        if (Target(ma.Expression, st) is not { } t)
        {
            throw Error(call, "unsupported call statement (only mutations of state collections)");
        }

        var coll = Get(st, t);
        var args = call.ArgumentList.Arguments;
        var method = ma.Name.Identifier.Text;
        Tx Arg(int i, TType? expected) => Expr(args[i].Expression, st, expected);
        Tx result = (coll.Type.Kind, method, args.Count) switch
        {
            (TKind.Set, "Add", 1) => new Tx($"{coll.P} \\cup {{{Arg(0, coll.Type.Elem).Text}}}", coll.Type, false),
            (TKind.Set, "Remove", 1) => new Tx($"{coll.P} \\ {{{Arg(0, coll.Type.Elem).Text}}}", coll.Type, false),
            (TKind.Set, "UnionWith", 1) => new Tx($"{coll.P} \\cup {Arg(0, coll.Type).P}", coll.Type, false),
            (TKind.Set, "ExceptWith", 1) => new Tx($"{coll.P} \\ {Arg(0, coll.Type).P}", coll.Type, false),
            (TKind.Set, "IntersectWith", 1) => new Tx($"{coll.P} \\cap {Arg(0, coll.Type).P}", coll.Type, false),
            (TKind.Set, "Clear", 0) => new Tx("{}", coll.Type, true),
            (TKind.Seq, "Add" or "Enqueue", 1) => new Tx($"Append({coll.Text}, {Arg(0, coll.Type.Elem).Text})", coll.Type, true),
            (TKind.Seq, "Dequeue", 0) => new Tx($"Tail({coll.Text})", coll.Type, true),
            (TKind.Seq, "RemoveAt", 1) when args[0].Expression.ToString() == "0" => new Tx($"Tail({coll.Text})", coll.Type, true),
            (TKind.Seq, "Clear", 0) => new Tx("<<>>", coll.Type, true),
            (TKind.Map, "Add", 2) or (TKind.Map, "TryAdd", 2) => new Tx($"({Arg(0, coll.Type.Key).P} :> {Arg(1, coll.Type.Elem).P}) @@ {coll.P}", coll.Type, false),
            (TKind.Map, "Remove", 1) => RemoveKey(coll, Arg(0, coll.Type.Key)),
            (TKind.Map, "Clear", 0) => new Tx("<<>>", coll.Type, true),
            _ => throw Error(call, $"unsupported mutation '{method}' on {coll.Type.Kind}"),
        };
        if (coll.Type.Kind == TKind.Map && method == "TryAdd")
        {
            // TryAdd keeps an existing entry.
            var key = Arg(0, coll.Type.Key);
            result = new Tx($"IF {key.P} \\in DOMAIN {coll.P} THEN {coll.Text} ELSE {result.Text}", coll.Type, false);
        }

        Set(st, t, result);
    }

    private Tx RemoveKey(Tx map, Tx key)
    {
        var k = Fresh("k");
        return new Tx($"[{k} \\in DOMAIN {map.P} \\ {{{key.Text}}} |-> {map.P}[{k}]]", map.Type, true);
    }

    private string Fresh(string hint)
    {
        var name = hint;
        int i = 1;
        while (usedNames.Contains(name) || activeBound.Contains(name) || Reserved.Contains(name))
        {
            name = hint + (++i).ToString(CultureInfo.InvariantCulture);
        }

        return name;
    }

    // ---------------------------------------------------------------- invariants & properties

    private ExpressionSyntax? SingleReturn(SyntaxNode node, BlockSyntax? body, ArrowExpressionClauseSyntax? arrow, ExecState st)
    {
        if (arrow is not null)
        {
            return arrow.Expression;
        }

        if (body is null)
        {
            return null;
        }

        foreach (var s in body.Statements)
        {
            switch (s)
            {
                case LocalDeclarationStatementSyntax local:
                    foreach (var v in local.Declaration.Variables)
                    {
                        st.Locals[v.Identifier.Text] = Expr(v.Initializer?.Value ?? throw Error(local, "local needs initializer"), st, null);
                    }

                    break;
                case ReturnStatementSyntax { Expression: { } re }:
                    return re;
                default:
                    throw Error(s, "predicates must be `=> expr` or locals followed by `return expr;`");
            }
        }

        throw Error(node, "predicate has no return");
    }

    private (string Name, string Body) Invariant(MemberDeclarationSyntax member)
    {
        var st = FreshState(initial: false);
        switch (member)
        {
            case MethodDeclarationSyntax m when m.ParameterList.Parameters.Count == 0:
                return (Id(m.Identifier.Text), Expr(SingleReturn(m, m.Body, m.ExpressionBody, st) ?? throw Error(m, "empty invariant"), st, TType.Bool).Text);
            case MethodDeclarationSyntax m when m.ParameterList.Parameters.Count == 1:
                st.Locals[m.ParameterList.Parameters[0].Identifier.Text] = new Tx("@model", TType.Unknown, true);
                return (Id(m.Identifier.Text), Expr(SingleReturn(m, m.Body, m.ExpressionBody, st) ?? throw Error(m, "empty invariant"), st, TType.Bool).Text);
            case PropertyDeclarationSyntax p:
            {
                var getter = p.AccessorList?.Accessors.FirstOrDefault(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
                var expr = p.ExpressionBody?.Expression ?? SingleReturn(p, getter?.Body, getter?.ExpressionBody, st) ?? throw Error(p, "empty invariant");
                return (Id(p.Identifier.Text), Expr(expr, st, TType.Bool).Text);
            }

            default:
                throw Error(member, "unsupported invariant shape");
        }
    }

    private string StepInvariant(MethodDeclarationSyntax m)
    {
        var st = FreshState(initial: false);
        var ps = m.ParameterList.Parameters;
        if (ps.Count == 2)
        {
            st.Locals[ps[0].Identifier.Text] = new Tx("@model", TType.Unknown, true);
            st.Locals[ps[1].Identifier.Text] = new Tx("@model'", TType.Unknown, true);
        }
        else if (ps.Count == 1)
        {
            st.Locals[ps[0].Identifier.Text] = new Tx("@model'", TType.Unknown, true);
        }
        else
        {
            throw Error(m, "step invariant must take (before, after) or (after)");
        }

        return Expr(SingleReturn(m, m.Body, m.ExpressionBody, st) ?? throw Error(m, "empty step invariant"), st, TType.Bool).Text;
    }

    private (string Name, string Body) Property(MemberDeclarationSyntax member)
    {
        ExpressionSyntax? expr;
        string name;
        var st = FreshState(initial: false);
        switch (member)
        {
            case PropertyDeclarationSyntax p:
            {
                name = p.Identifier.Text;
                var getter = p.AccessorList?.Accessors.FirstOrDefault(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
                expr = p.ExpressionBody?.Expression ?? p.Initializer?.Value ?? SingleReturn(p, getter?.Body, getter?.ExpressionBody, st);
                break;
            }

            case FieldDeclarationSyntax f:
                name = f.Declaration.Variables[0].Identifier.Text;
                expr = f.Declaration.Variables[0].Initializer?.Value;
                break;
            case MethodDeclarationSyntax m:
                name = m.Identifier.Text;
                expr = SingleReturn(m, m.Body, m.ExpressionBody, st);
                break;
            default:
                throw Error(member, "unsupported [TlaProperty] member");
        }

        if (expr is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax ma } inv ||
            ma.Expression.ToString() != "TlaTemporal")
        {
            throw Error(member, "[TlaProperty] must be TlaTemporal.Always/Eventually/LeadsTo/AlwaysEventually(...)");
        }

        var kind = ma.Name.Identifier.Text;
        string Pred(int i) => Lambda(inv.ArgumentList.Arguments[i].Expression, st);
        var body = kind switch
        {
            "Always" => $"[]({Pred(0)})",
            "Eventually" => $"<>({Pred(0)})",
            "AlwaysEventually" => $"[]<>({Pred(0)})",
            "LeadsTo" => $"({Pred(0)}) ~> ({Pred(1)})",
            _ => throw Error(inv, "unknown TlaTemporal operator"),
        };
        return (Id(name), body);
    }

    private string Lambda(ExpressionSyntax e, ExecState outer)
    {
        var st = outer.Fork();
        switch (e)
        {
            case SimpleLambdaExpressionSyntax s when s.ExpressionBody is not null:
                st.Locals[s.Parameter.Identifier.Text] = new Tx("@model", TType.Unknown, true);
                return Expr(s.ExpressionBody, st, TType.Bool).Text;
            case ParenthesizedLambdaExpressionSyntax p when p.ExpressionBody is not null && p.ParameterList.Parameters.Count == 1:
                st.Locals[p.ParameterList.Parameters[0].Identifier.Text] = new Tx("@model", TType.Unknown, true);
                return Expr(p.ExpressionBody, st, TType.Bool).Text;
            default:
                throw Error(e, "expected a single-parameter expression lambda");
        }
    }

    // ---------------------------------------------------------------- expressions

    private Tx Expr(ExpressionSyntax e, ExecState st, TType? expected)
    {
        switch (e)
        {
            case ParenthesizedExpressionSyntax p:
                return Expr(p.Expression, st, expected);
            case LiteralExpressionSyntax lit:
                return lit.Kind() switch
                {
                    SyntaxKind.TrueLiteralExpression => new Tx("TRUE", TType.Bool, true),
                    SyntaxKind.FalseLiteralExpression => new Tx("FALSE", TType.Bool, true),
                    SyntaxKind.NumericLiteralExpression => new Tx(Convert.ToString(lit.Token.Value, CultureInfo.InvariantCulture)!, TType.Int, true),
                    SyntaxKind.StringLiteralExpression or SyntaxKind.CharacterLiteralExpression => new Tx(CVal.Quote(lit.Token.ValueText), TType.Str, true),
                    _ => throw Error(e, "unsupported literal"),
                };
            case IdentifierNameSyntax id:
                return Identifier(id, st);
            case ThisExpressionSyntax:
                return new Tx("@model", TType.Unknown, true);
            case MemberAccessExpressionSyntax ma:
                return MemberAccess(ma, st);
            case ElementAccessExpressionSyntax ea:
            {
                var coll = Expr(ea.Expression, st, null);
                var key = Expr(ea.ArgumentList.Arguments[0].Expression, st, coll.Type.Key);
                return coll.Type.Kind switch
                {
                    TKind.Map => new Tx($"{coll.P}[{key.Text}]", coll.Type.Elem ?? TType.Unknown, true),
                    TKind.Seq => new Tx($"{coll.P}[{Plus1(key)}]", coll.Type.Elem ?? TType.Unknown, true),
                    _ => throw Error(e, "indexing needs a map or list"),
                };
            }

            case PrefixUnaryExpressionSyntax pre:
            {
                var operand = Expr(pre.Operand, st, null);
                return pre.Kind() switch
                {
                    SyntaxKind.LogicalNotExpression => NotTx(operand),
                    SyntaxKind.UnaryMinusExpression => new Tx("-" + operand.P, TType.Int, false),
                    SyntaxKind.UnaryPlusExpression => operand,
                    _ => throw Error(e, "unsupported unary operator"),
                };
            }

            case BinaryExpressionSyntax bin:
                return Binary(bin, st);
            case ConditionalExpressionSyntax c:
            {
                var cond = Expr(c.Condition, st, TType.Bool);
                var a = Expr(c.WhenTrue, st, expected);
                var b = Expr(c.WhenFalse, st, expected ?? a.Type);
                return new Tx($"IF {cond.Text} THEN {a.Text} ELSE {b.Text}", a.Type.Kind == TKind.Unknown ? b.Type : a.Type, false);
            }

            case InvocationExpressionSyntax inv:
                return Invocation(inv, st, expected);
            case ObjectCreationExpressionSyntax oc:
                return Creation(oc.Initializer, TypeOf(oc.Type), st, e);
            case ImplicitObjectCreationExpressionSyntax ioc:
                return Creation(ioc.Initializer, expected ?? throw Error(e, "target-typed new() needs a known type"), st, e);
            case CollectionExpressionSyntax ce:
            {
                var t = expected ?? new TType(TKind.Seq);
                var items = ce.Elements.Select(el => el is ExpressionElementSyntax x ? Expr(x.Expression, st, t.Elem).Text : throw Error(el, "spread elements are not supported")).ToList();
                return t.Kind switch
                {
                    TKind.Set => new Tx("{" + string.Join(", ", items) + "}", t, true),
                    TKind.Map when items.Count == 0 => new Tx("<<>>", t, true),
                    TKind.Seq or TKind.Unknown => new Tx("<<" + string.Join(", ", items) + ">>", t.Kind == TKind.Unknown ? new TType(TKind.Seq) : t, true),
                    _ => throw Error(e, "unsupported collection expression target"),
                };
            }

            case ArrayCreationExpressionSyntax ac when ac.Initializer is not null:
                return Creation(ac.Initializer, TypeOf(ac.Type), st, e);
            case ImplicitArrayCreationExpressionSyntax iac:
                return Creation(iac.Initializer, expected ?? new TType(TKind.Seq), st, e);
            case CastExpressionSyntax cast:
                return Expr(cast.Expression, st, expected);
            case CheckedExpressionSyntax chk:
                return Expr(chk.Expression, st, expected);
            default:
                throw Error(e, "unsupported expression");
        }
    }

    private Tx Identifier(IdentifierNameSyntax id, ExecState st)
    {
        var name = id.Identifier.Text;
        if (st.Locals.TryGetValue(name, out var local))
        {
            return local;
        }

        if (st.Vars.TryGetValue(name, out var v))
        {
            return v;
        }

        if (constants.TryGetValue(name, out var c))
        {
            return new Tx(c.Tla, c.Type, true);
        }

        throw Error(id, $"unknown identifier '{name}'");
    }

    private Tx StateField(Tx model, string field, ExecState st, SyntaxNode node)
    {
        if (!st.Vars.ContainsKey(field))
        {
            throw Error(node, $"'{field}' is not a [TlaState] member");
        }

        var v = stateVars.First(x => x.CsName == field);
        return model.Text switch
        {
            "@model" => st.Vars[field],
            "@model'" => new Tx(v.Tla + "'", v.Type, true),
            _ => throw Error(node, "unexpected model reference"),
        };
    }

    private Tx MemberAccess(MemberAccessExpressionSyntax ma, ExecState st)
    {
        var member = ma.Name.Identifier.Text;
        if (ma.Expression is IdentifierNameSyntax enumId && enums.TryGetValue(enumId.Identifier.Text, out var members) &&
            !st.Locals.ContainsKey(enumId.Identifier.Text) && !st.Vars.ContainsKey(enumId.Identifier.Text))
        {
            if (!members.Contains(member))
            {
                throw Error(ma, $"'{member}' is not a member of enum {enumId.Identifier.Text}");
            }

            return new Tx(CVal.Quote(member), new TType(TKind.Str, Enum: enumId.Identifier.Text), true);
        }

        if (ma.Expression is IdentifierNameSyntax typeId && typeId.Identifier.Text == type.Identifier.Text && constants.TryGetValue(member, out var c))
        {
            return new Tx(c.Tla, c.Type, true);
        }

        var target = Expr(ma.Expression, st, null);
        if (target.Text is "@model" or "@model'")
        {
            return StateField(target, member, st, ma);
        }

        return (target.Type.Kind, member) switch
        {
            (TKind.Set, "Count") => new Tx($"Cardinality({target.Text})", TType.Int, true),
            (TKind.Seq, "Count" or "Length") => new Tx($"Len({target.Text})", TType.Int, true),
            (TKind.Map, "Count") => new Tx($"Cardinality(DOMAIN {target.P})", TType.Int, true),
            (TKind.Map, "Keys") => new Tx($"DOMAIN {target.P}", new TType(TKind.Set, target.Type.Key), false),
            (TKind.Map, "Values") => new Tx("@values:" + target.P, new TType(TKind.Unknown, target.Type.Elem, target.Type.Key, "@values"), true),
            (TKind.Unknown, "Count") when target.Type.Enum == "@values" => new Tx($"Cardinality(DOMAIN {target.Text["@values:".Length..]})", TType.Int, true),
            (TKind.Str, "Length") => new Tx($"Len({target.Text})", TType.Int, true),
            _ => throw Error(ma, $"unsupported member '{member}' on {target.Type.Kind}"),
        };
    }

    private Iter IterOf(Tx coll, SyntaxNode node)
    {
        if (coll.Type.Enum == "@values")
        {
            var map = coll.Text["@values:".Length..];
            return new Iter($"DOMAIN {map}", k => $"{map}[{k}]", coll.Type.Elem ?? TType.Unknown, false, "k");
        }

        return coll.Type.Kind switch
        {
            TKind.Set => new Iter(coll.Text, x => x, coll.Type.Elem ?? TType.Unknown, true, "x"),
            TKind.Seq => new Iter($"DOMAIN {coll.P}", i => $"{coll.P}[{i}]", coll.Type.Elem ?? TType.Unknown, false, "i"),
            TKind.Map => throw Error(node, "iterate a dictionary through .Keys or .Values"),
            _ => throw Error(node, "expected a collection"),
        };
    }

    private Tx Quantified(Iter it, LambdaExpressionSyntax lambda, ExecState st, Func<string, string, string> build, TType resultType, bool atomic = false)
    {
        string param;
        ExpressionSyntax body;
        switch (lambda)
        {
            case SimpleLambdaExpressionSyntax s when s.ExpressionBody is not null:
                param = s.Parameter.Identifier.Text;
                body = s.ExpressionBody;
                break;
            case ParenthesizedLambdaExpressionSyntax p when p.ExpressionBody is not null && p.ParameterList.Parameters.Count == 1:
                param = p.ParameterList.Parameters[0].Identifier.Text;
                body = p.ExpressionBody;
                break;
            default:
                throw Error(lambda, "expected a single-parameter expression lambda");
        }

        var bound = Fresh(it.BindsElement ? param : it.BoundHint);
        activeBound.Add(bound);
        try
        {
            var inner = st.Fork();
            inner.Guards = st.Guards;
            inner.Locals[param] = new Tx(it.Elem(bound), it.ElemType, true);
            var predicate = Expr(body, inner, null);
            return new Tx(build(bound, predicate.Text), resultType, atomic);
        }
        finally
        {
            activeBound.Remove(bound);
        }
    }

    private Tx Invocation(InvocationExpressionSyntax inv, ExecState st, TType? expected)
    {
        var args = inv.ArgumentList.Arguments;
        if (inv.Expression is IdentifierNameSyntax fn)
        {
            if (helpers.TryGetValue(fn.Identifier.Text, out var helper))
            {
                return Inline(helper, args, st, inv, null);
            }

            throw Error(inv, $"unknown method '{fn.Identifier.Text}'");
        }

        if (inv.Expression is not MemberAccessExpressionSyntax ma)
        {
            throw Error(inv, "unsupported call");
        }

        var method = ma.Name.Identifier.Text;
        var owner = ma.Expression.ToString();
        if (owner == "Tla" && method == "Implies" && args.Count == 2)
        {
            return new Tx($"{Expr(args[0].Expression, st, TType.Bool).P} => {Expr(args[1].Expression, st, TType.Bool).P}", TType.Bool, false);
        }

        if (owner == "Math" && (method == "Max" || method == "Min") && args.Count == 2)
        {
            var a = Expr(args[0].Expression, st, TType.Int);
            var b = Expr(args[1].Expression, st, TType.Int);
            var op = method == "Max" ? ">=" : "=<";
            return new Tx($"IF {a.P} {op} {b.P} THEN {a.Text} ELSE {b.Text}", TType.Int, false);
        }

        if (owner == "Math" && method == "Abs" && args.Count == 1)
        {
            var a = Expr(args[0].Expression, st, TType.Int);
            return new Tx($"IF {a.P} < 0 THEN -{a.P} ELSE {a.Text}", TType.Int, false);
        }

        if (ma.Expression is ThisExpressionSyntax && helpers.TryGetValue(method, out var h))
        {
            return Inline(h, args, st, inv, null);
        }

        var target = Expr(ma.Expression, st, null);
        if (target.Text is "@model" or "@model'" && helpers.TryGetValue(method, out var mh))
        {
            return Inline(mh, args, st, inv, target);
        }

        LambdaExpressionSyntax Lam(int i) => args[i].Expression as LambdaExpressionSyntax ?? throw Error(args[i], "expected a lambda");
        var elemType = target.Type.Elem;
        switch (method, args.Count)
        {
            case ("Contains", 1) when target.Type.Kind == TKind.Set:
                return new Tx($"{Expr(args[0].Expression, st, elemType).P} \\in {target.P}", TType.Bool, false);
            case ("ContainsKey", 1) when target.Type.Kind == TKind.Map:
                return new Tx($"{Expr(args[0].Expression, st, target.Type.Key).P} \\in DOMAIN {target.P}", TType.Bool, false);
            case ("GetValueOrDefault", 2) when target.Type.Kind == TKind.Map:
            {
                var k = Expr(args[0].Expression, st, target.Type.Key);
                var d = Expr(args[1].Expression, st, target.Type.Elem);
                return new Tx($"IF {k.P} \\in DOMAIN {target.P} THEN {target.P}[{k.Text}] ELSE {d.Text}", target.Type.Elem ?? TType.Unknown, false);
            }

            case ("ContainsValue", 1) when target.Type.Kind == TKind.Map:
            {
                var v = Expr(args[0].Expression, st, target.Type.Elem);
                var k = Fresh("k");
                return new Tx($"\\E {k} \\in DOMAIN {target.P} : {target.P}[{k}] = {v.P}", TType.Bool, false);
            }

            case ("SetEquals", 1):
                return new Tx($"{target.P} = {Expr(args[0].Expression, st, target.Type).P}", TType.Bool, false);
            case ("IsSubsetOf", 1):
                return new Tx($"{target.P} \\subseteq {Expr(args[0].Expression, st, target.Type).P}", TType.Bool, false);
            case ("IsSupersetOf", 1):
                return new Tx($"{Expr(args[0].Expression, st, target.Type).P} \\subseteq {target.P}", TType.Bool, false);
            case ("Overlaps", 1):
                return new Tx($"{target.P} \\cap {Expr(args[0].Expression, st, target.Type).P} # {{}}", TType.Bool, false);
            case ("Equals", 1):
                return new Tx($"{target.P} = {Expr(args[0].Expression, st, target.Type).P}", TType.Bool, false);
        }

        var it = IterOf(target, inv);
        switch (method, args.Count)
        {
            case ("Contains", 1):
            {
                var x = Expr(args[0].Expression, st, it.ElemType);
                var b = Fresh(it.BoundHint);
                return new Tx($"\\E {b} \\in {it.Domain} : {it.Elem(b)} = {x.P}", TType.Bool, false);
            }

            case ("Any", 0):
                return new Tx($"{it.Domain} # {{}}", TType.Bool, false);
            case ("Count", 0):
                return new Tx($"Cardinality({it.Domain})", TType.Int, true);
            case ("Any", 1):
                return Quantified(it, Lam(0), st, (b, p) => $"\\E {b} \\in {it.Domain} : {p}", TType.Bool);
            case ("All", 1):
                return Quantified(it, Lam(0), st, (b, p) => $"\\A {b} \\in {it.Domain} : {p}", TType.Bool);
            case ("Count", 1):
                return Quantified(it, Lam(0), st, (b, p) => $"Cardinality({{{b} \\in {it.Domain} : {p}}})", TType.Int, atomic: true);
            case ("Where", 1) when it.BindsElement:
                return Quantified(it, Lam(0), st, (b, p) => $"{{{b} \\in {it.Domain} : {p}}}", target.Type, atomic: true);
            case ("Select", 1) when it.BindsElement:
                return Quantified(it, Lam(0), st, (b, p) => $"{{{p} : {b} \\in {it.Domain}}}", new TType(TKind.Set), atomic: true);
            case ("ToHashSet", 0):
            {
                var b = Fresh(it.BoundHint);
                return it.BindsElement ? target : new Tx($"{{{it.Elem(b)} : {b} \\in {it.Domain}}}", new TType(TKind.Set, it.ElemType), true);
            }
        }

        _ = expected;
        throw Error(inv, $"unsupported method '{method}' on {target.Type.Kind}");
    }

    private Tx Inline(MethodDeclarationSyntax helper, SeparatedSyntaxList<ArgumentSyntax> args, ExecState st, SyntaxNode call, Tx? model)
    {
        var name = helper.Identifier.Text;
        if (inlining.Contains(name))
        {
            throw Error(call, $"recursive helper '{name}' cannot be inlined");
        }

        var ps = helper.ParameterList.Parameters;
        if (ps.Count != args.Count)
        {
            throw Error(call, $"helper '{name}' expects {ps.Count} argument(s)");
        }

        var inner = st.Fork();
        inner.Guards = st.Guards;
        inner.Locals.Clear();
        if (model is { Text: "@model'" })
        {
            throw Error(call, "helpers on the primed model are not supported; inline the expression");
        }

        for (int i = 0; i < ps.Count; i++)
        {
            var pt = ps[i].Type is null ? null : TypeOf(ps[i].Type!);
            var val = Expr(args[i].Expression, st, pt);
            inner.Locals[ps[i].Identifier.Text] = val.Atomic ? val : new Tx("(" + val.Text + ")", val.Type, true);
        }

        inlining.Push(name);
        try
        {
            var body = SingleReturn(helper, helper.Body, helper.ExpressionBody, inner) ?? throw Error(helper, "helper has no body");
            return Expr(body, inner, helper.ReturnType is { } rt ? TypeOf(rt) : null);
        }
        finally
        {
            inlining.Pop();
        }
    }

    private Tx Creation(InitializerExpressionSyntax? init, TType t, ExecState st, SyntaxNode node)
    {
        var exprs = init?.Expressions ?? default;
        switch (t.Kind)
        {
            case TKind.Set:
                return new Tx("{" + string.Join(", ", exprs.Select(x => Expr(x, st, t.Elem).Text)) + "}", t, true);
            case TKind.Seq:
                return new Tx("<<" + string.Join(", ", exprs.Select(x => Expr(x, st, t.Elem).Text)) + ">>", t, true);
            case TKind.Map:
            {
                if (exprs.Count == 0)
                {
                    return new Tx("<<>>", t, true);
                }

                var parts = new List<string>();
                foreach (var x in exprs)
                {
                    switch (x)
                    {
                        case AssignmentExpressionSyntax { Left: ImplicitElementAccessSyntax ie } a:
                            parts.Add($"{Expr(ie.ArgumentList.Arguments[0].Expression, st, t.Key).P} :> {Expr(a.Right, st, t.Elem).P}");
                            break;
                        case InitializerExpressionSyntax { Expressions.Count: 2 } kv:
                            parts.Add($"{Expr(kv.Expressions[0], st, t.Key).P} :> {Expr(kv.Expressions[1], st, t.Elem).P}");
                            break;
                        default:
                            throw Error(x, "unsupported dictionary initializer entry");
                    }
                }

                return new Tx("(" + string.Join(" @@ ", parts) + ")", t, true);
            }

            default:
                throw Error(node, "unsupported object creation (sets, lists, arrays and dictionaries only)");
        }
    }

    private Tx Binary(BinaryExpressionSyntax bin, ExecState st)
    {
        var l = Expr(bin.Left, st, null);
        var r = Expr(bin.Right, st, l.Type.Kind == TKind.Unknown ? null : l.Type);
        string? op = bin.Kind() switch
        {
            SyntaxKind.AddExpression when l.Type.Kind == TKind.Str || r.Type.Kind == TKind.Str => "\\o",
            SyntaxKind.AddExpression => "+",
            SyntaxKind.SubtractExpression => "-",
            SyntaxKind.MultiplyExpression => "*",
            SyntaxKind.DivideExpression => "\\div",
            SyntaxKind.ModuloExpression => "%",
            SyntaxKind.LogicalAndExpression => "/\\",
            SyntaxKind.LogicalOrExpression => "\\/",
            SyntaxKind.EqualsExpression => "=",
            SyntaxKind.NotEqualsExpression => "#",
            SyntaxKind.LessThanExpression => "<",
            SyntaxKind.LessThanOrEqualExpression => "=<",
            SyntaxKind.GreaterThanExpression => ">",
            SyntaxKind.GreaterThanOrEqualExpression => ">=",
            SyntaxKind.ExclusiveOrExpression when l.Type.Kind == TKind.Bool => "#",
            _ => null,
        };
        if (op is null)
        {
            throw Error(bin, "unsupported binary operator");
        }

        var type = bin.Kind() switch
        {
            SyntaxKind.AddExpression or SyntaxKind.SubtractExpression or SyntaxKind.MultiplyExpression or
            SyntaxKind.DivideExpression or SyntaxKind.ModuloExpression => l.Type.Kind == TKind.Str ? TType.Str : TType.Int,
            _ => TType.Bool,
        };
        string? neg = op switch
        {
            "=" => "#",
            "#" => "=",
            "<" => ">=",
            ">=" => "<",
            ">" => "=<",
            "=<" => ">",
            _ => null,
        };
        return new Tx($"{l.P} {op} {r.P}", type, false, neg is null ? null : $"{l.P} {neg} {r.P}");
    }
}
