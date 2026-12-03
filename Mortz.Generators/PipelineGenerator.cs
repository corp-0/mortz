using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Mortz.Generators;

[Generator]
public sealed class PipelineGenerator : IIncrementalGenerator
{
    private const string NAMESPACE = "Mortz.Core.Systems";
    private const string SERVER_NAMESPACE = NAMESPACE + ".Server";
    private const string SYSTEM_ATTRIBUTE = NAMESPACE + ".SystemAttribute";
    private const string SYSTEM_INTERFACE = NAMESPACE + ".ISystem";
    private const string STAGE_ENUM = NAMESPACE + ".Stage";
    private const string COMMAND_STAGE = "COMMAND";

    private static readonly DiagnosticDescriptor _systemWithoutAttribute = new(
        "MZ5010", "System without [System]",
        "{0} implements ISystem but has no [System]: say which stage it runs in, or it never runs",
        "Mortz.Systems", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _attributeWithoutSystem = new(
        "MZ5011", "[System] without ISystem",
        "{0} has [System] but does not implement ISystem: the pipeline cannot run it",
        "Mortz.Systems", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _stageCycle = new(
        "MZ5012", "Cycle in a stage",
        "Stage {0} has an ordering cycle among: {1}",
        "Mortz.Systems", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _dependencyOutsideStage = new(
        "MZ5013", "Dependency outside the stage",
        "{0} depends on {1} in stage {2}, but {1} is not a system of stage {2}",
        "Mortz.Systems", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _unreadableDependency = new(
        "MZ5014", "Dependency that is not a system type",
        "{0} has a dependency that is null or not a class: name each system with typeof(XSystem)",
        "Mortz.Systems", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _predictedCommand = new(
        "MZ5015", "Predicted command system",
        "{0} is Predicted in stage COMMAND: commands only run on the server",
        "Mortz.Systems", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _predictedServerSystem = new(
        "MZ5016", "Predicted server system",
        "{0} is Predicted but lives in " + SERVER_NAMESPACE + ": server rules never run on a client",
        "Mortz.Systems", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _predictedOnServerSystem = new(
        "MZ5017", "Predicted system depends on a server system",
        "{0} is Predicted but depends on {1}, which never runs in prediction: the client would run {0} without it",
        "Mortz.Systems", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterSourceOutput(context.CompilationProvider, static (output, compilation) => Emit(output, compilation));
    }

    private sealed record SystemRun(
        INamedTypeSymbol Type,
        string Stage,
        List<INamedTypeSymbol> DependsOn,
        bool HasUnreadableDependency,
        bool Predicted,
        bool FedOnClient,
        Location Location)
    {
        public string Key => KeyOf(Type);
    }

    private static void Emit(SourceProductionContext output, Compilation compilation)
    {
        INamedTypeSymbol? stageEnum = compilation.Assembly.GetTypeByMetadataName(STAGE_ENUM);
        if (stageEnum is null)
            return;
        if (compilation.Assembly.GetTypeByMetadataName(SYSTEM_ATTRIBUTE) is null)
            return;

        bool isValid = true;
        List<SystemRun> runs = [];
        foreach (INamedTypeSymbol type in ListClasses(compilation.Assembly.GlobalNamespace))
        {
            if (type.IsAbstract)
                continue;
            SystemRun? run = ReadRun(type, stageEnum);
            if (!IsSound(output, type, run))
                isValid = false;
            if (run is not null)
                runs.Add(run);
        }

        if (!AreDependenciesSound(output, runs))
            isValid = false;
        if (!isValid)
            return;

        List<SystemRun> command = [];
        List<SystemRun> step = [];
        foreach (string stage in ListStages(stageEnum))
        {
            List<SystemRun> stageRuns = ListStageRuns(runs, stage);
            List<SystemRun> ordered = SortStage(stageRuns, out List<SystemRun> stuck);
            if (stuck.Count > 0)
            {
                ReportCycle(output, stage, stuck);
                return;
            }

            if (stage == COMMAND_STAGE)
                command.AddRange(ordered);
            else
                step.AddRange(ordered);
        }

        List<SystemRun> prediction = [];
        foreach (SystemRun run in step)
        {
            if (run.Predicted)
                prediction.Add(run);
        }

        output.AddSource("Pipelines.g.cs", SourceText.From(EmitPipelines(command, step, prediction), Encoding.UTF8));
    }

    private static IEnumerable<INamedTypeSymbol> ListClasses(INamespaceSymbol root)
    {
        Stack<INamespaceOrTypeSymbol> pending = new();
        pending.Push(root);
        while (pending.Count > 0)
        {
            INamespaceOrTypeSymbol current = pending.Pop();
            foreach (ISymbol member in current.GetMembers())
            {
                if (member is INamespaceSymbol ns)
                {
                    pending.Push(ns);
                    continue;
                }

                if (member is not INamedTypeSymbol type)
                    continue;
                pending.Push(type);
                if (type.TypeKind == TypeKind.Class)
                    yield return type;
            }
        }
    }

    private static List<string> ListStages(INamedTypeSymbol stageEnum)
    {
        List<(long Value, string Name)> members = [];
        foreach (ISymbol member in stageEnum.GetMembers())
        {
            if (member is IFieldSymbol { HasConstantValue: true } field)
                members.Add((Convert.ToInt64(field.ConstantValue), field.Name));
        }

        members.Sort();
        List<string> stages = [];
        foreach ((long _, string name) in members)
        {
            stages.Add(name);
        }

        return stages;
    }

    private static SystemRun? ReadRun(INamedTypeSymbol type, INamedTypeSymbol stageEnum)
    {
        foreach (AttributeData attribute in type.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() != SYSTEM_ATTRIBUTE)
                continue;
            if (attribute.ConstructorArguments.Length == 0)
                continue;
            return ReadRun(type, attribute, stageEnum);
        }

        return null;
    }

    private static SystemRun ReadRun(INamedTypeSymbol type, AttributeData attribute, INamedTypeSymbol stageEnum)
    {
        string stage = ReadStage(attribute.ConstructorArguments[0], stageEnum);
        List<INamedTypeSymbol> dependsOn = [];
        bool hasUnreadableDependency = !TryReadDependencies(attribute, dependsOn);
        bool predicted = false;
        bool fedOnClient = false;
        foreach (KeyValuePair<string, TypedConstant> argument in attribute.NamedArguments)
        {
            if (argument.Key == "Predicted")
                predicted = argument.Value.Value is true;
            if (argument.Key == "FedOnClient")
                fedOnClient = argument.Value.Value is true;
        }

        Location location = attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? FindLocation(type);
        return new SystemRun(type, stage, dependsOn, hasUnreadableDependency, predicted, fedOnClient, location);
    }

    private static string ReadStage(TypedConstant argument, INamedTypeSymbol stageEnum)
    {
        foreach (ISymbol member in stageEnum.GetMembers())
        {
            if (member is IFieldSymbol { HasConstantValue: true } field && Equals(field.ConstantValue, argument.Value))
                return field.Name;
        }

        throw new InvalidOperationException($"Stage value {argument.Value} is not a member of {stageEnum.Name}.");
    }

    private static bool TryReadDependencies(AttributeData attribute, List<INamedTypeSymbol> dependencies)
    {
        if (attribute.ConstructorArguments.Length < 2)
            return true;
        TypedConstant argument = attribute.ConstructorArguments[1];
        if (argument.Kind != TypedConstantKind.Array)
            return false;
        if (argument.IsNull)
            return false;
        bool isReadable = true;
        foreach (TypedConstant value in argument.Values)
        {
            if (value.Value is INamedTypeSymbol { TypeKind: TypeKind.Class } dependency)
                dependencies.Add(dependency);
            else
                isReadable = false;
        }

        return isReadable;
    }

    private static bool IsSound(SourceProductionContext output, INamedTypeSymbol type, SystemRun? run)
    {
        bool isSystem = IsSystem(type);
        if (run is null)
        {
            if (!isSystem)
                return true;
            Report(output, _systemWithoutAttribute, FindLocation(type), type.Name);
            return false;
        }

        bool isSound = true;
        if (!isSystem)
        {
            Report(output, _attributeWithoutSystem, run.Location, type.Name);
            isSound = false;
        }

        if (run.HasUnreadableDependency)
        {
            Report(output, _unreadableDependency, run.Location, type.Name);
            isSound = false;
        }

        if (run.Predicted && run.Stage == COMMAND_STAGE)
        {
            Report(output, _predictedCommand, run.Location, type.Name);
            isSound = false;
        }

        if (run.Predicted && IsInServer(type))
        {
            Report(output, _predictedServerSystem, run.Location, type.Name);
            isSound = false;
        }

        return isSound;
    }

    private static bool IsSystem(INamedTypeSymbol type)
    {
        foreach (INamedTypeSymbol implemented in type.AllInterfaces)
        {
            if (implemented.ToDisplayString() == SYSTEM_INTERFACE)
                return true;
        }

        return false;
    }

    private static bool IsInServer(INamedTypeSymbol type)
    {
        string name = type.ContainingNamespace.ToDisplayString();
        if (name == SERVER_NAMESPACE)
            return true;
        return name.StartsWith(SERVER_NAMESPACE + ".", StringComparison.Ordinal);
    }

    private static bool AreDependenciesSound(SourceProductionContext output, List<SystemRun> runs)
    {
        Dictionary<string, SystemRun> byKey = [];
        foreach (SystemRun run in runs)
        {
            byKey[run.Key] = run;
        }

        bool areSound = true;
        foreach (SystemRun run in runs)
        {
            foreach (INamedTypeSymbol dependency in run.DependsOn)
            {
                if (!byKey.TryGetValue(KeyOf(dependency), out SystemRun? found) || found.Stage != run.Stage)
                {
                    Report(output, _dependencyOutsideStage, run.Location, run.Type.Name, dependency.Name, run.Stage);
                    areSound = false;
                    continue;
                }

                if (!run.Predicted || found.Predicted || found.FedOnClient)
                    continue;
                Report(output, _predictedOnServerSystem, run.Location, run.Type.Name, dependency.Name);
                areSound = false;
            }
        }

        return areSound;
    }

    private static List<SystemRun> ListStageRuns(List<SystemRun> runs, string stage)
    {
        List<SystemRun> stageRuns = [];
        foreach (SystemRun run in runs)
        {
            if (run.Stage == stage)
                stageRuns.Add(run);
        }

        return stageRuns;
    }

    private static List<SystemRun> SortStage(List<SystemRun> runs, out List<SystemRun> stuck)
    {
        Dictionary<string, int> incoming = [];
        Dictionary<string, List<SystemRun>> successors = [];
        foreach (SystemRun run in runs)
        {
            incoming[run.Key] = 0;
            successors[run.Key] = [];
        }

        foreach (SystemRun run in runs)
        {
            foreach (INamedTypeSymbol dependency in run.DependsOn)
            {
                successors[KeyOf(dependency)].Add(run);
                incoming[run.Key]++;
            }
        }

        List<SystemRun> ready = [];
        foreach (SystemRun run in runs)
        {
            if (incoming[run.Key] == 0)
                ready.Add(run);
        }

        List<SystemRun> ordered = [];
        HashSet<string> orderedKeys = [];
        while (ready.Count > 0)
        {
            int first = FindFirstByName(ready);
            SystemRun next = ready[first];
            ready.RemoveAt(first);
            ordered.Add(next);
            orderedKeys.Add(next.Key);
            foreach (SystemRun successor in successors[next.Key])
            {
                incoming[successor.Key]--;
                if (incoming[successor.Key] == 0)
                    ready.Add(successor);
            }
        }

        stuck = [];
        foreach (SystemRun run in runs)
        {
            if (!orderedKeys.Contains(run.Key))
                stuck.Add(run);
        }

        stuck.Sort(static (a, b) => string.CompareOrdinal(a.Type.Name, b.Type.Name));
        return ordered;
    }

    private static int FindFirstByName(List<SystemRun> candidates)
    {
        int first = 0;
        for (int index = 1; index < candidates.Count; index++)
        {
            int comparison = string.CompareOrdinal(candidates[index].Type.Name, candidates[first].Type.Name);
            if (comparison == 0)
                comparison = string.CompareOrdinal(candidates[index].Key, candidates[first].Key);
            if (comparison < 0)
                first = index;
        }

        return first;
    }

    private static void ReportCycle(SourceProductionContext output, string stage, List<SystemRun> stuck)
    {
        List<string> names = [];
        foreach (SystemRun run in stuck)
        {
            names.Add(run.Type.Name);
        }

        Report(output, _stageCycle, stuck[0].Location, stage, string.Join(", ", names));
    }

    private static string EmitPipelines(List<SystemRun> command, List<SystemRun> step, List<SystemRun> prediction)
    {
        StringBuilder source = new();
        source.AppendLine("// <auto-generated/>");
        source.AppendLine("#nullable enable");
        source.AppendLine($"namespace {NAMESPACE};");
        source.AppendLine();
        source.AppendLine("internal static class Pipelines");
        source.AppendLine("{");
        AppendBuild(source, "BuildCommand", command);
        source.AppendLine();
        AppendStagedBuild(source, "BuildStep", step);
        source.AppendLine();
        AppendBuild(source, "BuildPrediction", prediction);
        source.AppendLine("}");
        return source.ToString();
    }

    private static void AppendBuild(StringBuilder source, string name, List<SystemRun> systems)
    {
        source.AppendLine($"    public static global::{SYSTEM_INTERFACE}[] {name}()");
        source.AppendLine("    {");
        source.AppendLine("        return");
        source.AppendLine("        [");
        foreach (SystemRun system in systems)
        {
            source.AppendLine($"            new {system.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}(),");
        }

        source.AppendLine("        ];");
        source.AppendLine("    }");
    }

    private static void AppendStagedBuild(StringBuilder source, string name, List<SystemRun> systems)
    {
        source.AppendLine($"    public static (global::{STAGE_ENUM} Stage, global::{SYSTEM_INTERFACE} System)[] {name}()");
        source.AppendLine("    {");
        source.AppendLine("        return");
        source.AppendLine("        [");
        foreach (SystemRun system in systems)
        {
            string type = system.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            source.AppendLine($"            (global::{STAGE_ENUM}.{system.Stage}, new {type}()),");
        }

        source.AppendLine("        ];");
        source.AppendLine("    }");
    }

    private static Location FindLocation(INamedTypeSymbol type) => type.Locations.FirstOrDefault() ?? Location.None;

    private static string KeyOf(INamedTypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    private static void Report(SourceProductionContext output, DiagnosticDescriptor descriptor, Location location,
        params object[] arguments)
    {
        output.ReportDiagnostic(Diagnostic.Create(descriptor, location, arguments));
    }
}
