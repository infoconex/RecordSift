using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal sealed class Callable
{
    public string Name { get; set; }
    public string File { get; set; }
    public int Line { get; set; }
    public int Lines { get; set; }
    public int Complexity { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string Fingerprint { get; set; }
}

internal sealed class ProjectMetrics
{
    public string Project { get; set; }
    public string Group { get; set; }
    public int Files { get; set; }
    public int PhysicalLines { get; set; }
    public int Classes { get; set; }
    public int Interfaces { get; set; }
    public int NamedTypes { get; set; }
    public int Methods { get; set; }
    public int LocalFunctions { get; set; }
    public int Accessors { get; set; }
    public int TotalComplexity { get; set; }
    public List<Callable> Callables { get; set; } = new List<Callable>();
}

internal static class SourceMetrics
{
    private static readonly CSharpParseOptions ParseOptions =
        new CSharpParseOptions(LanguageVersion.CSharp7_3, preprocessorSymbols: new[] { "TRACE" });

    private static int Complexity(SyntaxNode body)
    {
        if (body == null) return 0;
        int count = 1;
        foreach (var node in body.DescendantNodesAndSelf(n => !(n is LocalFunctionStatementSyntax)))
        {
            if (node is IfStatementSyntax || node is ForStatementSyntax ||
                node is ForEachStatementSyntax || node is ForEachVariableStatementSyntax ||
                node is WhileStatementSyntax || node is DoStatementSyntax ||
                node is CaseSwitchLabelSyntax || node is CasePatternSwitchLabelSyntax ||
                node is CatchClauseSyntax || node is ConditionalExpressionSyntax ||
                node.IsKind(SyntaxKind.LogicalAndExpression) ||
                node.IsKind(SyntaxKind.LogicalOrExpression) ||
                node.IsKind(SyntaxKind.CoalesceExpression))
                count++;
        }
        return count;
    }

    private static SyntaxNode Body(SyntaxNode node)
    {
        var method = node as BaseMethodDeclarationSyntax;
        if (method != null)
            return method.Body != null ? (SyntaxNode)method.Body : method.ExpressionBody?.Expression;
        var local = node as LocalFunctionStatementSyntax;
        if (local != null)
            return local.Body != null ? (SyntaxNode)local.Body : local.ExpressionBody?.Expression;
        return null;
    }

    private static string Name(SyntaxNode node)
    {
        if (node is MethodDeclarationSyntax method) return method.Identifier.ValueText;
        if (node is ConstructorDeclarationSyntax constructor) return constructor.Identifier.ValueText;
        if (node is DestructorDeclarationSyntax destructor) return "~" + destructor.Identifier.ValueText;
        if (node is OperatorDeclarationSyntax op) return "operator " + op.OperatorToken.Text;
        if (node is ConversionOperatorDeclarationSyntax conversion) return "operator " + conversion.Type;
        if (node is LocalFunctionStatementSyntax local) return local.Identifier.ValueText;
        return node.Kind().ToString();
    }

    private static string Fingerprint(SyntaxNode body)
    {
        if (body == null) return null;
        var tokens = body.DescendantTokens().Select(t => t.Text).ToArray();
        if (tokens.Length < 20) return null;
        var text = string.Join("\u001f", tokens);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    internal static void AnalyzeFile(ProjectMetrics project, string source, string file)
    {
        var tree = CSharpSyntaxTree.ParseText(source, ParseOptions, file);
        var errors = tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        if (errors.Length != 0)
            throw new InvalidOperationException("C# parse error in " + file + ": " + errors[0].Id);

        project.Files++;
        project.PhysicalLines += source.Length == 0 ? 0 :
            tree.GetText().Lines.Count - ((source.EndsWith("\n") || source.EndsWith("\r")) ? 1 : 0);
        foreach (var node in tree.GetRoot().DescendantNodes())
        {
            if (node is ClassDeclarationSyntax) project.Classes++;
            if (node is InterfaceDeclarationSyntax) project.Interfaces++;
            if (node is BaseTypeDeclarationSyntax || node is DelegateDeclarationSyntax) project.NamedTypes++;
            if (node is AccessorDeclarationSyntax) project.Accessors++;
            bool method = node is BaseMethodDeclarationSyntax;
            bool local = node is LocalFunctionStatementSyntax;
            if (!method && !local) continue;
            if (method) project.Methods++;
            if (local) project.LocalFunctions++;
            var body = Body(node);
            int complexity = Complexity(body);
            var span = tree.GetLineSpan(node.Span);
            var type = node.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault();
            var item = new Callable
            {
                Name = (type == null ? "" : type.Identifier.ValueText + ".") + Name(node),
                File = file,
                Line = span.StartLinePosition.Line + 1,
                Lines = span.EndLinePosition.Line - span.StartLinePosition.Line + 1,
                Complexity = complexity,
                Fingerprint = project.Group == "production" &&
                    !file.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase) ? Fingerprint(body) : null
            };
            project.TotalComplexity += complexity;
            project.Callables.Add(item);
        }
    }

    private static IEnumerable<string> Sources(string root, string project)
    {
        var projectDirectory = Path.GetDirectoryName(project);
        foreach (var element in XDocument.Load(project).Descendants().Where(e => e.Name.LocalName == "Compile"))
        {
            string include = (string)element.Attribute("Include");
            if (string.IsNullOrWhiteSpace(include) || include.IndexOfAny(new[] { '*', '?' }) >= 0)
                throw new InvalidOperationException("Unsupported Compile item in " + project);
            string full = Path.GetFullPath(Path.Combine(projectDirectory, include.Replace('\\', Path.DirectorySeparatorChar)));
            string relative = Path.GetRelativePath(root, full);
            if (relative.StartsWith(".." + Path.DirectorySeparatorChar) || Path.IsPathRooted(relative) || !File.Exists(full))
                throw new InvalidOperationException("Invalid source in " + project);
            yield return full;
        }
    }

    private static string Relative(string root, string path)
    {
        return Path.GetRelativePath(root, path).Replace('\\', '/');
    }

    private static string Cell(object value)
    {
        return value.ToString().Replace("|", "\\|").Replace("\n", " ");
    }

    private static void Run(string root, string output)
    {
        var projects = new List<ProjectMetrics>();
        foreach (string group in new[] { "src", "tests" })
        {
            string directory = Path.Combine(root, group);
            var paths = Directory.GetFiles(directory, "*.csproj", SearchOption.AllDirectories)
                .Where(p => !Relative(root, p).Split('/').Any(s => s == "bin" || s == "obj"))
                .OrderBy(p => p, StringComparer.Ordinal);
            foreach (string path in paths)
            {
                var project = new ProjectMetrics
                {
                    Project = Relative(root, path),
                    Group = group == "src" ? "production" : "test"
                };
                foreach (string source in Sources(root, path))
                    AnalyzeFile(project, File.ReadAllText(source), Relative(root, source));
                if (project.Files == 0 || project.NamedTypes == 0 || project.Methods == 0)
                    throw new InvalidOperationException("Empty project metrics for " + project.Project);
                projects.Add(project);
            }
        }
        if (!projects.Any(p => p.Group == "production") || !projects.Any(p => p.Group == "test"))
            throw new InvalidOperationException("Production and test projects are required.");

        var production = projects.Where(p => p.Group == "production").SelectMany(p => p.Callables).ToList();
        var hotspots = production.OrderByDescending(c => c.Complexity).ThenByDescending(c => c.Lines)
            .ThenBy(c => c.File, StringComparer.Ordinal).Take(20).ToArray();
        var duplicates = production.Where(c => c.Fingerprint != null).GroupBy(c => c.Fingerprint)
            .Where(g => g.Count() > 1).Select(g => g.ToArray()).OrderByDescending(g => g.Length).ToArray();
        string warningLog = Path.Combine(output, "build-warnings.log");
        var warnings = File.ReadAllLines(warningLog)
            .Where(l => Regex.IsMatch(l, @"\bwarning\s+[A-Za-z]+\d+:", RegexOptions.IgnoreCase))
            .Select(l => l.Trim().Replace(root, "<root>", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal).ToArray();
        var summary = new
        {
            Parser = typeof(CSharpSyntaxTree).Assembly.GetName().Version.ToString(),
            Language = "C# 7.3, TRACE",
            Projects = projects,
            ProductionHotspots = hotspots,
            DuplicateBodyCandidates = duplicates,
            UniqueBuildWarningLines = warnings
        };
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "summary.json"),
            JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
        var lines = new List<string>
        {
            "# RecordSift source metrics", "",
            "Roslyn syntax measurements use C# 7.3 with TRACE. Complexity is a documented syntax-based estimate.", "",
            "| Project | Physical lines | Classes | Interfaces | Named types | Methods | Local functions | Accessors | Complexity |",
            "| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |"
        };
        foreach (var p in projects)
            lines.Add("| " + string.Join(" | ", new object[] { p.Project, p.PhysicalLines, p.Classes, p.Interfaces,
                p.NamedTypes, p.Methods, p.LocalFunctions, p.Accessors, p.TotalComplexity }.Select(Cell)) + " |");
        lines.AddRange(new[] { "", "## Production methods to inspect", "",
            "| Method | Source | Lines | Complexity |", "| :--- | :--- | ---: | ---: |" });
        foreach (var c in hotspots)
            lines.Add("| " + string.Join(" | ", new object[] { c.Name, c.File + ":" + c.Line, c.Lines, c.Complexity }.Select(Cell)) + " |");
        lines.AddRange(new[] { "", "## Other indicators", "",
            "- Unique build warning lines: " + warnings.Length + ".",
            "- Repeated method-body token groups: " + duplicates.Length + ".",
            "- Cognitive complexity and maintainability index are not measured. No thresholds are enforced.", "" });
        File.WriteAllLines(Path.Combine(output, "summary.md"), lines);
    }

    private static void SelfTest()
    {
        var p = new ProjectMetrics { Group = "production" };
        const string source = "interface IExample { void Run(); }\n" +
            "class Example { public int Run(int x) { if (x > 0 && x < 10) return 1; return 0; } " +
            "public int Nested(int x) { int Local(int y) { if (y > 0) return 1; return 0; } return Local(x); } }";
        AnalyzeFile(p, source, "Example.cs");
        if (p.Classes != 1 || p.Interfaces != 1 || p.Methods != 3 || p.LocalFunctions != 1 ||
            p.Callables.Single(c => c.Name == "Example.Run").Complexity != 3 ||
            p.Callables.Single(c => c.Name == "Example.Nested").Complexity != 1 ||
            p.Callables.Single(c => c.Name == "Example.Local").Complexity != 2)
            throw new InvalidOperationException("Source metrics self-test failed.");
        var duplicateTree = CSharpSyntaxTree.ParseText(
            "class C { int A(int x) { int y = x + 1; if (y > 2) return y; return 0; } " +
            "int B(int x) { int y = x + 1; if (y > 2) return y; return 0; } " +
            "int D(int x) { int y = x + 1; if (y > 3) return y; return 0; } }", ParseOptions);
        var fingerprints = duplicateTree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Select(m => Fingerprint(m.Body)).ToArray();
        if (fingerprints[0] == null || fingerprints[0] != fingerprints[1] || fingerprints[0] == fingerprints[2])
            throw new InvalidOperationException("Source metrics duplicate self-test failed.");
        Console.WriteLine("Source metrics self-test passed.");
    }

    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--self-test") { SelfTest(); return 0; }
        if (args.Length != 4 || args[0] != "--root" || args[2] != "--output")
            throw new ArgumentException("Usage: --root <repository> --output <directory>");
        Run(Path.GetFullPath(args[1]), Path.GetFullPath(args[3]));
        return 0;
    }
}
