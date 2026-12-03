using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Mortz.Generators;

[Generator]
public sealed class VerbGenerator : IIncrementalGenerator
{
    private const string CORE_ASSEMBLY = "Mortz.Core";
    private const string CLIENT_ASSEMBLY = "Mortz.Client";
    private const string COMMAND_ATTRIBUTE = "Mortz.Core.Ecs.CommandAttribute";
    private const string VERB_ATTRIBUTE = "Mortz.Core.Ecs.VerbAttribute";
    private const string MAY_OMIT_ATTRIBUTE = "Mortz.Core.Ecs.MayOmitAttribute";
    private const string ADMIN_ONLY_INTERFACE = "Mortz.Core.Commands.IAdminOnly";
    private const string CHEAT_INTERFACE = "Mortz.Core.Commands.ICheat";
    private const string FOR_EVERYONE_ARGUMENT = "IsForEveryone";
    private const string READER_BASE = "Mortz.Client.Console.ConsoleArg<T>";
    private const string CONSOLE = "global::Mortz.Client.Console";

    private static readonly DiagnosticDescriptor _verbWithoutCommand = new(
        "MZ5020", "[Verb] without [Command]",
        "{0} has [Verb] but no [Command]: only commands travel to the server",
        "Mortz.Verbs", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _parameterWithoutReader = new(
        "MZ5021", "Verb parameter without a console reader",
        "{0}.{1} is a {2}, which the console cannot read: add a ConsoleArg<{2}>",
        "Mortz.Verbs", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _duplicateReader = new(
        "MZ5022", "Two console readers for one type",
        "{0} and {1} both read {2}: the console needs one reader per type",
        "Mortz.Verbs", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _duplicateVerb = new(
        "MZ5023", "Two commands with one verb",
        "{0} and {1} are both the verb '{2}'",
        "Mortz.Verbs", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _verbWithoutGate = new(
        "MZ5024", "[Verb] open to everyone by accident",
        "{0} has [Verb] but neither ICheat nor IAdminOnly: gate it, or say [Verb(..., " + FOR_EVERYONE_ARGUMENT +
        " = true)] if every player may use it",
        "Mortz.Verbs", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _missingType = new(
        "MZ5025", "Verb gate type not found",
        "{0} was not found in Mortz.Core: verbs are gated by it, so a rename or move must update VerbGenerator",
        "Mortz.Verbs", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterSourceOutput(context.CompilationProvider, static (output, compilation) => Emit(output, compilation));
    }

    private sealed record VerbParameter(string Name, string Type, string ReaderType, bool MayOmit);

    private sealed record Verb(string Type, string Name, string Description, List<VerbParameter> Parameters);

    private static void Emit(SourceProductionContext output, Compilation compilation)
    {
        if (compilation.AssemblyName != CLIENT_ASSEMBLY)
            return;
        IAssemblySymbol? core = null;
        foreach (IAssemblySymbol assembly in compilation.SourceModule.ReferencedAssemblySymbols)
        {
            if (assembly.Name == CORE_ASSEMBLY)
                core = assembly;
        }

        if (core is null)
            return;
        INamedTypeSymbol? adminOnly = Resolve(output, core, ADMIN_ONLY_INTERFACE);
        INamedTypeSymbol? cheat = Resolve(output, core, CHEAT_INTERFACE);
        if (adminOnly is null || cheat is null)
            return;

        bool isValid = true;
        Dictionary<string, string> readers = [];
        List<INamedTypeSymbol> clientTypes = [];
        CollectTypes(compilation.Assembly.GlobalNamespace, clientTypes);
        foreach (INamedTypeSymbol type in clientTypes)
        {
            if (type.IsAbstract || type.TypeKind != TypeKind.Class)
                continue;
            if (FindReadType(type) is not { } readType)
                continue;
            string key = readType.ToDisplayString();
            string readerType = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            if (readers.TryGetValue(key, out string? existing))
            {
                output.ReportDiagnostic(Diagnostic.Create(_duplicateReader, Location.None, existing, readerType, key));
                isValid = false;
                continue;
            }

            readers[key] = readerType;
        }

        List<INamedTypeSymbol> coreTypes = [];
        CollectTypes(core.GlobalNamespace, coreTypes);
        SortedDictionary<string, Verb> verbs = new(StringComparer.Ordinal);
        foreach (INamedTypeSymbol type in coreTypes)
        {
            if (type.TypeKind != TypeKind.Struct)
                continue;
            if (FindAttribute(type.GetAttributes(), VERB_ATTRIBUTE) is not { } attribute)
                continue;
            if (FindAttribute(type.GetAttributes(), COMMAND_ATTRIBUTE) is null)
            {
                output.ReportDiagnostic(Diagnostic.Create(_verbWithoutCommand, Location.None, type.Name));
                isValid = false;
                continue;
            }

            if (!HasStatedAudience(type, attribute, adminOnly, cheat))
            {
                output.ReportDiagnostic(Diagnostic.Create(_verbWithoutGate, Location.None, type.Name));
                isValid = false;
                continue;
            }

            Verb? verb = ReadVerb(output, type, attribute, readers);
            if (verb is null)
            {
                isValid = false;
                continue;
            }

            if (verbs.TryGetValue(verb.Name, out Verb? clash))
            {
                output.ReportDiagnostic(Diagnostic.Create(_duplicateVerb, Location.None, clash.Type, verb.Type,
                    verb.Name));
                isValid = false;
                continue;
            }

            verbs[verb.Name] = verb;
        }

        if (!isValid)
            return;
        output.AddSource("CommandVerbs.g.cs", SourceText.From(EmitVerbs(verbs.Values), Encoding.UTF8));
    }

    private static INamedTypeSymbol? Resolve(SourceProductionContext output, IAssemblySymbol core,
        string metadataName)
    {
        INamedTypeSymbol? type = core.GetTypeByMetadataName(metadataName);
        if (type is null)
            output.ReportDiagnostic(Diagnostic.Create(_missingType, Location.None, metadataName));
        return type;
    }

    private static bool HasStatedAudience(INamedTypeSymbol type, AttributeData verb, INamedTypeSymbol adminOnly,
        INamedTypeSymbol cheat)
    {
        foreach (INamedTypeSymbol implemented in type.AllInterfaces)
        {
            if (SymbolEqualityComparer.Default.Equals(implemented, cheat))
                return true;
            if (SymbolEqualityComparer.Default.Equals(implemented, adminOnly))
                return true;
        }

        foreach (KeyValuePair<string, TypedConstant> named in verb.NamedArguments)
        {
            if (named.Key == FOR_EVERYONE_ARGUMENT && named.Value.Value is true)
                return true;
        }

        return false;
    }

    private static void CollectTypes(INamespaceSymbol scope, List<INamedTypeSymbol> found)
    {
        foreach (ISymbol member in scope.GetMembers())
        {
            if (member is INamespaceSymbol nested)
                CollectTypes(nested, found);
            if (member is INamedTypeSymbol type)
                found.Add(type);
        }
    }

    private static ITypeSymbol? FindReadType(INamedTypeSymbol type)
    {
        INamedTypeSymbol? current = type.BaseType;
        while (current is not null)
        {
            if (current.IsGenericType && current.OriginalDefinition.ToDisplayString() == READER_BASE)
                return current.TypeArguments[0];
            current = current.BaseType;
        }

        return null;
    }

    private static AttributeData? FindAttribute(ImmutableArray<AttributeData> attributes, string name)
    {
        foreach (AttributeData attribute in attributes)
        {
            if (attribute.AttributeClass?.ToDisplayString() == name)
                return attribute;
        }

        return null;
    }

    private static Verb? ReadVerb(SourceProductionContext output, INamedTypeSymbol type, AttributeData attribute,
        Dictionary<string, string> readers)
    {
        string name = (string)attribute.ConstructorArguments[0].Value!;
        string description = "";
        foreach (KeyValuePair<string, TypedConstant> named in attribute.NamedArguments)
        {
            if (named.Key == "Description")
                description = (string)named.Value.Value!;
        }

        IMethodSymbol? constructor = null;
        foreach (IMethodSymbol candidate in type.InstanceConstructors)
        {
            if (candidate.DeclaredAccessibility != Accessibility.Public)
                continue;
            if (constructor is null || candidate.Parameters.Length > constructor.Parameters.Length)
                constructor = candidate;
        }

        if (constructor is null)
            return null;
        List<VerbParameter> parameters = [];
        bool isValid = true;
        foreach (IParameterSymbol parameter in constructor.Parameters)
        {
            string parameterType = parameter.Type.ToDisplayString();
            if (!readers.TryGetValue(parameterType, out string? readerType))
            {
                output.ReportDiagnostic(Diagnostic.Create(_parameterWithoutReader, Location.None, type.Name,
                    parameter.Name, parameter.Type.Name));
                isValid = false;
                continue;
            }

            bool mayOmit = FindAttribute(parameter.GetAttributes(), MAY_OMIT_ATTRIBUTE) is not null;
            parameters.Add(new VerbParameter(parameter.Name,
                parameter.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), readerType, mayOmit));
        }

        if (!isValid)
            return null;
        return new Verb(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), name, description,
            parameters);
    }

    private static string EmitVerbs(IEnumerable<Verb> verbs)
    {
        SortedDictionary<string, string> used = new(StringComparer.Ordinal);
        foreach (Verb verb in verbs)
        {
            foreach (VerbParameter parameter in verb.Parameters)
            {
                used[parameter.ReaderType] = FieldName(parameter.ReaderType);
            }
        }

        StringBuilder source = new();
        source.AppendLine("// <auto-generated/>");
        source.AppendLine("#nullable enable");
        source.AppendLine("namespace Mortz.Client.Console;");
        source.AppendLine();
        source.AppendLine("public static class CommandVerbs");
        source.AppendLine("{");
        foreach (KeyValuePair<string, string> reader in used)
        {
            source.AppendLine($"    private static readonly {reader.Key} {reader.Value} = new();");
        }

        source.AppendLine();
        EmitList(source, verbs);
        source.AppendLine();
        EmitParse(source, verbs);
        foreach (Verb verb in verbs)
        {
            source.AppendLine();
            EmitParseVerb(source, verb, used);
        }

        source.AppendLine("}");
        return source.ToString();
    }

    private static string FieldName(string readerType)
    {
        string simple = readerType.Substring(readerType.LastIndexOf('.') + 1);
        return "_" + char.ToLowerInvariant(simple[0]) + simple.Substring(1);
    }

    private static string Quote(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static string ParseName(Verb verb)
    {
        string simple = verb.Type.Substring(verb.Type.LastIndexOf('.') + 1);
        return "Parse" + simple;
    }

    private static void EmitList(StringBuilder source, IEnumerable<Verb> verbs)
    {
        source.AppendLine(
            $"    public static global::System.Collections.Immutable.ImmutableArray<{CONSOLE}.ConsoleVerb> List() =>");
        source.AppendLine("    [");
        foreach (Verb verb in verbs)
        {
            source.AppendLine(
                $"        new {CONSOLE}.ConsoleVerb({Quote(verb.Name)}, {Quote(verb.Description)}, typeof({verb.Type}),");
            source.AppendLine("        [");
            foreach (VerbParameter parameter in verb.Parameters)
            {
                string mayOmit = parameter.MayOmit ? "true" : "false";
                source.AppendLine(
                    $"            new {CONSOLE}.VerbArgument({Quote(parameter.Name)}, typeof({parameter.Type}), {FieldName(parameter.ReaderType)}, {mayOmit}),");
            }

            source.AppendLine("        ]),");
        }

        source.AppendLine("    ];");
    }

    private static void EmitParse(StringBuilder source, IEnumerable<Verb> verbs)
    {
        source.AppendLine(
            $"    public static {CONSOLE}.ParsedLine Parse({CONSOLE}.ConsoleVerb verb, {CONSOLE}.ArgScope scope)");
        source.AppendLine("    {");
        foreach (Verb verb in verbs)
        {
            source.AppendLine($"        if (verb.ResultType == typeof({verb.Type}))");
            source.AppendLine($"            return {ParseName(verb)}(scope);");
        }

        source.AppendLine(
            "        throw new global::System.InvalidOperationException($\"{verb.Name} is not a command verb.\");");
        source.AppendLine("    }");
    }

    private static void EmitParseVerb(StringBuilder source, Verb verb, SortedDictionary<string, string> used)
    {
        source.AppendLine($"    private static {CONSOLE}.ParsedLine {ParseName(verb)}({CONSOLE}.ArgScope scope)");
        source.AppendLine("    {");
        source.AppendLine($"        {CONSOLE}.ArgWords words = new(scope);");
        for (int i = 0; i < verb.Parameters.Count; i++)
        {
            VerbParameter parameter = verb.Parameters[i];
            source.AppendLine(
                $"        global::System.Collections.Generic.List<{parameter.Type}> values{i} = [];");
        }

        for (int i = 0; i < verb.Parameters.Count; i++)
        {
            VerbParameter parameter = verb.Parameters[i];
            string mayOmit = parameter.MayOmit ? "true" : "false";
            source.AppendLine(
                $"        if (words.Read({used[parameter.ReaderType]}, {Quote(parameter.Name)}, {mayOmit}, values{i}) is {{ }} error{i})");
            source.AppendLine($"            return new {CONSOLE}.LineError(error{i});");
        }

        source.AppendLine("        if (words.FindLeftoverError() is { } leftover)");
        source.AppendLine($"            return new {CONSOLE}.LineError(leftover);");
        source.AppendLine(
            "        global::System.Collections.Immutable.ImmutableArray<global::Mortz.Core.Ecs.ComponentValue>.Builder commands = global::System.Collections.Immutable.ImmutableArray.CreateBuilder<global::Mortz.Core.Ecs.ComponentValue>();");
        StringBuilder arguments = new();
        string indent = "        ";
        for (int i = 0; i < verb.Parameters.Count; i++)
        {
            source.AppendLine($"{indent}foreach ({verb.Parameters[i].Type} value{i} in values{i})");
            indent += "    ";
            if (i > 0)
                arguments.Append(", ");
            arguments.Append($"value{i}");
        }

        source.AppendLine(
            $"{indent}commands.Add(new global::Mortz.Core.Ecs.ComponentValue<{verb.Type}>(new {verb.Type}({arguments})));");
        source.AppendLine($"        return new {CONSOLE}.CommandLine(commands.ToImmutable());");
        source.AppendLine("    }");
    }
}
