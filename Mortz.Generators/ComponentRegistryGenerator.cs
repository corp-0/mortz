using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Mortz.Generators;

[Generator]
public sealed class ComponentRegistryGenerator : IIncrementalGenerator
{
    private const string NAMESPACE = "Mortz.Core.Ecs";
    private const string COMPONENT_ATTRIBUTE = NAMESPACE + ".ComponentAttribute";
    private const string COMMAND_ATTRIBUTE = NAMESPACE + ".CommandAttribute";
    private const string TO_ENUM = NAMESPACE + ".To";
    private const string ENTITY_ID = NAMESPACE + ".EntityId";
    private const string RELATION_INTERFACE = NAMESPACE + ".IRelation";
    private const string EXPIRES_INTERFACE = "Mortz.Core.Components.IExpires";
    private const string ENDS_AT_DEATH_INTERFACE = "Mortz.Core.Components.IEndsAtDeath";
    private const string ADMIN_ONLY_INTERFACE = "Mortz.Core.Commands.IAdminOnly";
    private const string CHEAT_INTERFACE = "Mortz.Core.Commands.ICheat";
    private const string CHAT_LINE_INTERFACE = "Mortz.Core.Commands.IChatLine";
    private const string CODECS_CLASS = NAMESPACE + ".ComponentCodecs";
    private const string CHANGE_CODEC_CLASS = NAMESPACE + ".ChangeCodec";
    private const string PLAYER_STAT_ATTRIBUTE = "Mortz.Core.Match.Configuration.PlayerStatAttribute";
    private const string ZONE_STAT_ATTRIBUTE = "Mortz.Core.Match.Configuration.ZoneStatAttribute";

    private static readonly DiagnosticDescriptor _duplicateName = new(
        "MZ5001", "Two components with one name",
        "{0} and {1} share the name {2}: the registry and the wire need unique names",
        "Mortz.World", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _relationWithoutComponent = new(
        "MZ5002", "Relation without [Component]",
        "{0} is a relation without [Component]: say who sees it",
        "Mortz.World", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _unsupportedField = new(
        "MZ5003", "Component field has no codec",
        "{0} cannot be replicated: {1}",
        "Mortz.World", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _storedEntityId = new(
        "MZ5006", "Component stores an EntityId",
        "{0} stores an EntityId: link entities with a relation; only a [Command] carries ids",
        "Mortz.World", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _relationWithData = new(
        "MZ5005", "Relation with data",
        "{0} is a relation with fields: a relation is only a link, its fields would never be stored",
        "Mortz.World", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _missingType = new(
        "MZ5007", "Registry type not found",
        "{0} was not found: the registry sorts components by it, so a rename or move must update ComponentRegistryGenerator",
        "Mortz.World", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterSourceOutput(context.CompilationProvider, static (output, compilation) => Emit(output, compilation));
    }

    private sealed record KnownTypes(
        INamedTypeSymbol Component,
        INamedTypeSymbol Command,
        INamedTypeSymbol To,
        INamedTypeSymbol EntityId,
        INamedTypeSymbol Relation,
        INamedTypeSymbol Expires,
        INamedTypeSymbol EndsAtDeath,
        INamedTypeSymbol AdminOnly,
        INamedTypeSymbol Cheat,
        INamedTypeSymbol ChatLine);

    private sealed class Kind(INamedTypeSymbol type, KnownTypes known, string to, bool relation, bool command)
    {
        public bool Command { get; } = command;
        public bool Expires => Implements(Type, known.Expires);
        public bool EndsAtDeath => Implements(Type, known.EndsAtDeath);
        public bool AdminOnly => Implements(Type, known.AdminOnly);
        public bool Cheat => Implements(Type, known.Cheat);
        public bool ChatLine => Implements(Type, known.ChatLine);
        public INamedTypeSymbol Type { get; } = type;
        public string Name => Type.Name;
        public string FullName => Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        public string To { get; } = to;
        public bool Relation { get; } = relation;
        public string Signature { get; set; } = "";
        public string? HandWrite { get; set; }
        public string? HandRead { get; set; }
        public string? Equality { get; set; }
        public string Field => "_" + char.ToLowerInvariant(Name[0]) + Name.Substring(1);
    }

    private static void Emit(SourceProductionContext output, Compilation compilation)
    {
        if (compilation.Assembly.GetTypeByMetadataName(COMPONENT_ATTRIBUTE) is null)
            return;
        if (ResolveKnownTypes(output, compilation) is not { } known)
            return;

        List<Kind> found = [];
        foreach (INamedTypeSymbol type in ListTypes(compilation.Assembly.GlobalNamespace))
        {
            if (type.TypeKind != TypeKind.Struct)
                continue;
            bool relation = Implements(type, known.Relation);
            if (FindAttribute(type, known.Command) is not null)
            {
                found.Add(new Kind(type, known, "ONLY_SERVER", relation: false, command: true));
                continue;
            }

            AttributeData? marker = FindAttribute(type, known.Component);
            if (marker is null)
            {
                if (relation)
                    Report(output, _relationWithoutComponent, type, type.ToDisplayString());
                continue;
            }

            found.Add(new Kind(type, known, ReadEnumArgument(marker, known.To, "BOTH"),
                relation, command: false));
        }

        SortedDictionary<string, Kind> byName = new(StringComparer.Ordinal);
        foreach (Kind kind in found)
        {
            if (byName.TryGetValue(kind.Name, out Kind? first))
            {
                Report(output, _duplicateName, kind.Type, first.Type.ToDisplayString(), kind.Type.ToDisplayString(),
                    kind.Name);
                continue;
            }

            byName[kind.Name] = kind;
        }

        CodecWriter codecs = new();
        INamedTypeSymbol? handCodecs = compilation.Assembly.GetTypeByMetadataName(CODECS_CLASS);
        foreach (Kind kind in byName.Values)
        {
            if (kind.Relation)
            {
                CheckRelation(output, kind);
                kind.Signature = "relation";
                continue;
            }

            if (FindHandCodec(handCodecs, kind.Type) is { } hand)
            {
                kind.HandWrite = hand.Write;
                kind.HandRead = hand.Read;
                kind.Signature = $"hand:{DescribeShape(kind.Type, [])}:{DescribeHandCodec(handCodecs!, hand)}";
                continue;
            }

            List<string> problems = [];
            kind.Signature = codecs.Require(kind.Type, problems);
            foreach (string problem in problems)
            {
                Report(output, _unsupportedField, kind.Type, kind.Type.ToDisplayString(), problem);
            }

            if (!kind.Command && CodecWriter.HoldsEntityId(kind.Type, known.EntityId, []))
                Report(output, _storedEntityId, kind.Type, kind.Type.ToDisplayString());
        }

        foreach (Kind kind in byName.Values)
        {
            if (kind.Relation)
                continue;
            List<string> problems = [];
            kind.Equality = codecs.RequireEquality(kind.Type, problems);
            foreach (string problem in problems)
            {
                Report(output, _unsupportedField, kind.Type, kind.Type.ToDisplayString(), problem);
            }
        }

        List<string> sharedShapes =
        [
            $"changes|{DescribeChangeCodec(compilation)};",
            $"config|{DescribeConfigWire(compilation)};",
            $"stats|{DescribeStatOrder(compilation)};",
        ];
        output.AddSource("Registry.g.cs",
            SourceText.From(EmitRegistry(byName.Values.ToList(), codecs, sharedShapes), Encoding.UTF8));
    }

    private static KnownTypes? ResolveKnownTypes(SourceProductionContext output, Compilation compilation)
    {
        INamedTypeSymbol? component = Resolve(output, compilation, COMPONENT_ATTRIBUTE);
        INamedTypeSymbol? command = Resolve(output, compilation, COMMAND_ATTRIBUTE);
        INamedTypeSymbol? to = Resolve(output, compilation, TO_ENUM);
        INamedTypeSymbol? entityId = Resolve(output, compilation, ENTITY_ID);
        INamedTypeSymbol? relation = Resolve(output, compilation, RELATION_INTERFACE);
        INamedTypeSymbol? expires = Resolve(output, compilation, EXPIRES_INTERFACE);
        INamedTypeSymbol? endsAtDeath = Resolve(output, compilation, ENDS_AT_DEATH_INTERFACE);
        INamedTypeSymbol? adminOnly = Resolve(output, compilation, ADMIN_ONLY_INTERFACE);
        INamedTypeSymbol? cheat = Resolve(output, compilation, CHEAT_INTERFACE);
        INamedTypeSymbol? chatLine = Resolve(output, compilation, CHAT_LINE_INTERFACE);
        if (component is null || command is null || to is null || entityId is null || relation is null)
            return null;
        if (expires is null || endsAtDeath is null || adminOnly is null || cheat is null || chatLine is null)
            return null;
        return new KnownTypes(component, command, to, entityId, relation, expires, endsAtDeath, adminOnly, cheat,
            chatLine);
    }

    private static INamedTypeSymbol? Resolve(SourceProductionContext output, Compilation compilation,
        string metadataName)
    {
        INamedTypeSymbol? type = compilation.Assembly.GetTypeByMetadataName(metadataName);
        if (type is null)
            output.ReportDiagnostic(Diagnostic.Create(_missingType, Location.None, metadataName));
        return type;
    }

    private static void CheckRelation(SourceProductionContext output, Kind kind)
    {
        if (HasInstanceData(kind.Type))
            Report(output, _relationWithData, kind.Type, kind.Type.ToDisplayString());
    }

    private static (string Write, string Read)? FindHandCodec(INamedTypeSymbol? handCodecs, INamedTypeSymbol type)
    {
        if (handCodecs is null)
            return null;
        string? write = null;
        string? read = null;
        foreach (ISymbol member in handCodecs.GetMembers())
        {
            if (member is not IMethodSymbol { IsStatic: true } method)
                continue;
            if (method.Parameters.Length == 2 && SymbolEqualityComparer.Default.Equals(method.Parameters[1].Type, type))
                write = method.Name;
            if (method.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(method.ReturnType, type))
                read = method.Name;
        }

        if (write is null || read is null)
            return null;
        return (write, read);
    }

    private static bool HasInstanceData(INamedTypeSymbol type)
    {
        foreach (ISymbol member in type.GetMembers())
        {
            if (member.IsStatic)
                continue;
            if (member is IFieldSymbol { IsConst: false })
                return true;
            if (member is IPropertySymbol { IsIndexer: false })
                return true;
        }

        return false;
    }

    private static void Report(SourceProductionContext output, DiagnosticDescriptor descriptor, INamedTypeSymbol type,
        params object[] arguments)
    {
        Location location = type.Locations.FirstOrDefault() ?? Location.None;
        output.ReportDiagnostic(Diagnostic.Create(descriptor, location, arguments));
    }

    private static IEnumerable<INamedTypeSymbol> ListTypes(INamespaceSymbol root)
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
                yield return type;
            }
        }
    }

    private static AttributeData? FindAttribute(INamedTypeSymbol type, INamedTypeSymbol attributeClass)
    {
        foreach (AttributeData attribute in type.GetAttributes())
        {
            if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, attributeClass))
                return attribute;
        }

        return null;
    }

    private static string ReadEnumArgument(AttributeData attribute, INamedTypeSymbol enumSymbol, string fallback)
    {
        foreach (TypedConstant argument in attribute.ConstructorArguments)
        {
            if (argument.Type is not INamedTypeSymbol enumType)
                continue;
            if (!SymbolEqualityComparer.Default.Equals(enumType, enumSymbol))
                continue;
            foreach (ISymbol member in enumType.GetMembers())
            {
                if (member is IFieldSymbol { HasConstantValue: true } field && Equals(field.ConstantValue, argument.Value))
                    return field.Name;
            }
        }

        return fallback;
    }

    private static bool Implements(INamedTypeSymbol type, INamedTypeSymbol marker)
    {
        foreach (INamedTypeSymbol implemented in type.AllInterfaces)
        {
            if (SymbolEqualityComparer.Default.Equals(implemented, marker))
                return true;
        }

        return false;
    }

    private static string EmitRegistry(List<Kind> kinds, CodecWriter codecs, List<string> sharedShapes)
    {
        StringBuilder source = new();
        source.AppendLine("// <auto-generated/>");
        source.AppendLine("#nullable enable");
        source.AppendLine($"namespace {NAMESPACE};");
        source.AppendLine();
        source.AppendLine("public static class Registry");
        source.AppendLine("{");
        source.AppendLine($"    public const ulong SCHEMA_HASH = 0x{SchemaHash(kinds, sharedShapes):X16}UL;");
        source.AppendLine();
        for (int id = 0; id < kinds.Count; id++)
        {
            Kind kind = kinds[id];
            if (kind.Relation)
            {
                source.AppendLine(
                    $"    private static readonly RelationKind<{kind.FullName}> {kind.Field} = new({id}, \"{kind.Name}\", To.{kind.To});");
                continue;
            }

            string equality = "";
            if (kind.Equality is not null)
                equality = $", ComponentEquality.{kind.Equality}";
            string write = $"ComponentCodecs.{kind.HandWrite}";
            string read = $"ComponentCodecs.{kind.HandRead}";
            if (kind.HandWrite is null)
            {
                string codec = codecs.NameOf(kind.Type);
                write = $"ComponentCodecs.Write{codec}";
                read = $"ComponentCodecs.Read{codec}";
            }

            source.AppendLine(
                $"    private static readonly PlainKind<{kind.FullName}> {kind.Field} = new({id}, \"{kind.Name}\", To.{kind.To}, {write}, {read}{equality});");
        }

        source.AppendLine();
        AppendList(source, "ComponentKind", "All", kinds);
        AppendList(source, "PlainKind", "Components", kinds.Where(kind => !kind.Relation));
        AppendList(source, "RelationKind", "Relations", kinds.Where(kind => kind.Relation));
        AppendList(source, "PlainKind", "Commands", kinds.Where(kind => kind.Command));
        AppendList(source, "PlainKind", "Timers", kinds.Where(kind => kind.Expires));
        AppendList(source, "PlainKind", "EndsAtDeath", kinds.Where(kind => kind.EndsAtDeath));
        AppendList(source, "PlainKind", "AdminCommands", kinds.Where(kind => kind.Command && kind.AdminOnly));
        AppendList(source, "PlainKind", "Cheats", kinds.Where(kind => kind.Command && kind.Cheat));
        AppendList(source, "PlainKind", "ChatLines", kinds.Where(kind => kind.Command && kind.ChatLine));
        source.AppendLine("    public static ComponentKind Of<T>() where T : struct");
        source.AppendLine("    {");
        foreach (Kind kind in kinds)
        {
            source.AppendLine($"        if (typeof(T) == typeof({kind.FullName}))");
            source.AppendLine($"            return {kind.Field};");
        }

        source.AppendLine("        throw new global::System.InvalidOperationException($\"{typeof(T).Name} has no [Component].\");");
        source.AppendLine("    }");
        source.AppendLine("}");
        source.AppendLine();
        source.AppendLine("internal static partial class ComponentCodecs");
        source.AppendLine("{");
        source.Append(codecs.Methods);
        source.AppendLine("}");
        source.AppendLine();
        source.AppendLine("internal static class ComponentEquality");
        source.AppendLine("{");
        source.Append(codecs.Equalities);
        source.AppendLine("}");
        source.AppendLine();
        foreach (Kind kind in kinds)
        {
            if (!kind.Relation)
                source.AppendLine(
                    $"[global::System.Text.Json.Serialization.JsonDerivedType(typeof(ComponentValue<{kind.FullName}>), \"{kind.Name}\")]");
        }

        source.AppendLine("public abstract partial record ComponentValue;");
        return source.ToString();
    }

    private static void AppendList(StringBuilder source, string kindClass, string name, IEnumerable<Kind> kinds)
    {
        source.AppendLine(
            $"    public static readonly global::System.Collections.Immutable.ImmutableArray<{kindClass}> {name} =");
        source.AppendLine("    [");
        foreach (Kind kind in kinds)
        {
            source.AppendLine($"        {kind.Field},");
        }
        source.AppendLine("    ];");
        source.AppendLine();
    }

    private static ulong SchemaHash(List<Kind> kinds, List<string> sharedShapes)
    {
        List<string> lines = [.. sharedShapes];
        foreach (Kind kind in kinds)
        {
            lines.Add($"{kind.Name}|{kind.FullName}|{kind.To}|{kind.Command}|{kind.Signature};");
        }

        ulong hash = 14695981039346656037UL;
        foreach (string line in lines)
        {
            foreach (byte b in Encoding.UTF8.GetBytes(line))
            {
                hash ^= b;
                hash *= 1099511628211UL;
            }
        }

        return hash;
    }

    private static string DescribeChangeCodec(Compilation compilation)
    {
        INamedTypeSymbol? changeCodec = compilation.Assembly.GetTypeByMetadataName(CHANGE_CODEC_CLASS);
        if (changeCodec is null)
            return "";
        return DescribeSource(changeCodec);
    }

    private static string DescribeConfigWire(Compilation compilation)
    {
        INamedTypeSymbol? root = ConfigCodecGenerator.FindRoot(compilation);
        if (root is null)
            return "";
        return DescribeConfig(root, []);
    }

    private static string DescribeStatOrder(Compilation compilation)
    {
        List<IPropertySymbol> stats = [];
        foreach (INamedTypeSymbol type in ListTypes(compilation.Assembly.GlobalNamespace))
        {
            foreach (ISymbol member in type.GetMembers())
            {
                if (member is IPropertySymbol property && IsStat(property))
                    stats.Add(property);
            }
        }

        stats.Sort(CompareSourceOrder);
        List<string> names = [];
        foreach (IPropertySymbol stat in stats)
        {
            names.Add($"{stat.ContainingType.Name}.{stat.Name}");
        }

        return string.Join(",", names);
    }

    private static bool IsStat(IPropertySymbol property)
    {
        foreach (AttributeData attribute in property.GetAttributes())
        {
            string? name = attribute.AttributeClass?.ToDisplayString();
            if (name is PLAYER_STAT_ATTRIBUTE or ZONE_STAT_ATTRIBUTE)
                return true;
        }

        return false;
    }

    private static int CompareSourceOrder(ISymbol left, ISymbol right)
    {
        Location leftLocation = left.Locations[0];
        Location rightLocation = right.Locations[0];
        int byFile = string.CompareOrdinal(leftLocation.SourceTree?.FilePath, rightLocation.SourceTree?.FilePath);
        if (byFile != 0)
            return byFile;
        return leftLocation.SourceSpan.Start.CompareTo(rightLocation.SourceSpan.Start);
    }

    private static string DescribeHandCodec(INamedTypeSymbol handCodecs, (string Write, string Read) hand)
    {
        StringBuilder text = new();
        foreach (string name in new[] { hand.Write, hand.Read })
        {
            foreach (ISymbol method in handCodecs.GetMembers(name))
            {
                text.Append(DescribeSource(method));
            }
        }

        return text.ToString();
    }

    private static string DescribeSource(ISymbol symbol)
    {
        StringBuilder text = new();
        foreach (SyntaxReference reference in symbol.DeclaringSyntaxReferences)
        {
            foreach (SyntaxToken token in reference.GetSyntax().DescendantTokens())
            {
                text.Append(token.Text);
                text.Append(' ');
            }
        }

        return text.ToString();
    }

    private static string DescribeShape(ITypeSymbol type, HashSet<string> visited)
    {
        string name = type.ToDisplayString();
        if (type.SpecialType != SpecialType.None)
            return name;
        if (type is INamedTypeSymbol { TypeKind: TypeKind.Enum } enumType)
            return DescribeEnum(enumType);
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Struct } named)
            return name;
        if (!visited.Add(name))
            return name;
        if (named.IsGenericType)
        {
            List<string> arguments = [];
            foreach (ITypeSymbol argument in named.TypeArguments)
            {
                arguments.Add(DescribeShape(argument, visited));
            }

            return $"{named.Name}<{string.Join(",", arguments)}>";
        }

        List<string> properties = [];
        foreach (ISymbol member in named.GetMembers())
        {
            if (member is not IPropertySymbol { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public } property)
                continue;
            properties.Add($"{DescribeShape(property.Type, visited)} {property.Name}");
        }

        return $"{named.Name}({string.Join(",", properties)})";
    }

    private static string DescribeConfig(INamedTypeSymbol config, HashSet<string> visited)
    {
        if (!visited.Add(config.ToDisplayString()))
            return config.Name;
        List<string> parts = [];
        foreach (AttributeData variant in ConfigCodecGenerator.ListVariantCases(config))
        {
            if (variant.ConstructorArguments.Length != 3)
                continue;
            if (variant.ConstructorArguments[0].Value is not string id)
                continue;
            if (variant.ConstructorArguments[2].Value is not INamedTypeSymbol variantType)
                continue;
            parts.Add($"{id}={DescribeConfig(variantType, visited)}");
        }

        foreach (IPropertySymbol field in ConfigCodecGenerator.ListWireFields(config))
        {
            string shape;
            if (field.Type is INamedTypeSymbol { TypeKind: TypeKind.Class, SpecialType: SpecialType.None } section)
                shape = DescribeConfig(section, visited);
            else
                shape = DescribeShape(field.Type, visited);
            parts.Add($"{shape} {field.Name}");
        }

        return $"{config.Name}({string.Join(",", parts)})";
    }

    private static string DescribeEnum(INamedTypeSymbol enumType)
    {
        List<string> members = [];
        foreach (ISymbol member in enumType.GetMembers())
        {
            if (member is not IFieldSymbol { HasConstantValue: true } constant)
                continue;
            string value = Convert.ToString(constant.ConstantValue, CultureInfo.InvariantCulture);
            members.Add($"{constant.Name}={value}");
        }

        return $"{enumType.Name}:{enumType.EnumUnderlyingType?.ToDisplayString()}({string.Join(",", members)})";
    }

    private sealed class CodecWriter
    {
        private const string IO = "global::Mortz.Core.Ecs.ComponentIo";

        private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _signatures = new(StringComparer.Ordinal);
        private readonly HashSet<string> _taken = new(StringComparer.Ordinal);
        private readonly HashSet<string> _equalities = new(StringComparer.Ordinal);
        private readonly HashSet<string> _coverageChecked = new(StringComparer.Ordinal);

        public StringBuilder Methods { get; } = new();

        public StringBuilder Equalities { get; } = new();

        public string NameOf(ITypeSymbol type) => _names[Key(type)];

        public static bool HoldsEntityId(ITypeSymbol type, INamedTypeSymbol entityId, HashSet<string> visited)
        {
            if (SymbolEqualityComparer.Default.Equals(type, entityId))
                return true;
            if (!visited.Add(Key(type)))
                return false;
            if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
                return HoldsEntityId(nullable.TypeArguments[0], entityId, visited);
            if (IsImmutableArray(type, out ITypeSymbol? element))
                return HoldsEntityId(element!, entityId, visited);
            if (type is not INamedTypeSymbol { TypeKind: TypeKind.Struct } named)
                return false;
            if (FindConstructor(named) is not { } constructor)
                return false;
            foreach (IParameterSymbol parameter in constructor.Parameters)
            {
                if (HoldsEntityId(parameter.Type, entityId, visited))
                    return true;
            }

            return false;
        }

        private static bool HoldsArray(ITypeSymbol type, HashSet<string> visited)
        {
            if (type.SpecialType != SpecialType.None)
                return false;
            if (!visited.Add(Key(type)))
                return false;
            if (IsImmutableArray(type, out _))
                return true;
            if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
                return HoldsArray(nullable.TypeArguments[0], visited);
            if (type is not INamedTypeSymbol { TypeKind: TypeKind.Struct } named)
                return false;
            if (FindConstructor(named) is not { } constructor)
                return false;
            foreach (IParameterSymbol parameter in constructor.Parameters)
            {
                if (HoldsArray(parameter.Type, visited))
                    return true;
            }

            return false;
        }

        public string? RequireEquality(ITypeSymbol type, List<string> problems)
        {
            if (!HoldsArray(type, []))
                return null;
            string name = "Equal" + Reserve(type);
            if (!_equalities.Add(Key(type)))
                return name;
            StringBuilder body = new();
            if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
            {
                ITypeSymbol inner = nullable.TypeArguments[0];
                body.AppendLine("        if (a.HasValue != b.HasValue)");
                body.AppendLine("            return false;");
                body.AppendLine("        if (!a.HasValue)");
                body.AppendLine("            return true;");
                body.AppendLine($"        return {CompareExpression(inner, "a.Value", "b.Value", problems)};");
            }
            else if (IsImmutableArray(type, out ITypeSymbol? element))
            {
                body.AppendLine("        if (a.IsDefault || b.IsDefault)");
                body.AppendLine("            return a.IsDefault == b.IsDefault;");
                body.AppendLine("        if (a.Length != b.Length)");
                body.AppendLine("            return false;");
                body.AppendLine("        for (int i = 0; i < a.Length; i++)");
                body.AppendLine("        {");
                body.AppendLine($"            if (!{CompareExpression(element!, "a[i]", "b[i]", problems)})");
                body.AppendLine("                return false;");
                body.AppendLine("        }");
                body.AppendLine();
                body.AppendLine("        return true;");
            }
            else
            {
                INamedTypeSymbol named = (INamedTypeSymbol)type;
                IMethodSymbol constructor = FindConstructor(named)!;
                CheckCoverage(named, constructor, problems);
                foreach (IParameterSymbol parameter in constructor.Parameters)
                {
                    if (FindProperty(named, parameter.Name) is not { } property)
                        continue;
                    string a = "a." + property.Name;
                    string b = "b." + property.Name;
                    body.AppendLine($"        if (!{CompareExpression(parameter.Type, a, b, problems)})");
                    body.AppendLine("            return false;");
                }

                body.AppendLine("        return true;");
            }

            Equalities.AppendLine($"    public static bool {name}({Full(type)} a, {Full(type)} b)");
            Equalities.AppendLine("    {");
            Equalities.Append(body);
            Equalities.AppendLine("    }");
            Equalities.AppendLine();
            return name;
        }

        private string CompareExpression(ITypeSymbol type, string a, string b, List<string> problems)
        {
            if (RequireEquality(type, problems) is { } method)
                return $"{method}({a}, {b})";
            return $"global::System.Collections.Generic.EqualityComparer<{Full(type)}>.Default.Equals({a}, {b})";
        }

        private void CheckCoverage(INamedTypeSymbol type, IMethodSymbol constructor, List<string> problems)
        {
            if (!_coverageChecked.Add(Key(type)))
                return;
            HashSet<string> covered = new(StringComparer.Ordinal);
            foreach (IParameterSymbol parameter in constructor.Parameters)
            {
                if (FindProperty(type, parameter.Name) is { } property)
                    covered.Add(property.Name);
            }

            foreach (ISymbol member in type.GetMembers())
            {
                if (member is not IFieldSymbol { IsStatic: false, IsConst: false } field)
                    continue;
                string stored = field.Name;
                if (field.AssociatedSymbol is IPropertySymbol property)
                    stored = property.Name;
                if (!covered.Contains(stored))
                    problems.Add($"{type.ToDisplayString()}.{stored} is not a parameter of its widest public constructor");
            }
        }

        public string Require(ITypeSymbol type, List<string> problems)
        {
            string key = Key(type);
            if (_signatures.TryGetValue(key, out string? known))
                return known;
            string name = Reserve(type);
            _signatures[key] = "...";
            string signature;
            StringBuilder write = new();
            StringBuilder read = new();
            if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
            {
                ITypeSymbol inner = nullable.TypeArguments[0];
                signature = Field(inner, problems) + "?";
                write.AppendLine("        if (value is { } some)");
                write.AppendLine("        {");
                write.AppendLine("            writer.Write(true);");
                write.AppendLine($"            {WriteStatement(inner, "some")}");
                write.AppendLine("            return;");
                write.AppendLine("        }");
                write.AppendLine("        writer.Write(false);");
                read.AppendLine("        if (!reader.ReadBoolean())");
                read.AppendLine("            return null;");
                read.AppendLine($"        return {ReadExpression(inner)};");
            }
            else if (IsImmutableArray(type, out ITypeSymbol? element))
            {
                string items = $"global::System.Collections.Immutable.ImmutableArray<{Full(element!)}>";
                signature = Field(element!, problems) + "[]";
                write.AppendLine("        if (value.IsDefault)");
                write.AppendLine("        {");
                write.AppendLine("            writer.Write(0);");
                write.AppendLine("            return;");
                write.AppendLine("        }");
                write.AppendLine("        writer.Write(value.Length);");
                write.AppendLine($"        foreach ({Full(element!)} item in value)");
                write.AppendLine($"            {WriteStatement(element!, "item")}");
                read.AppendLine($"        int count = {IO}.ReadCount(reader);");
                read.AppendLine($"        {items}.Builder items = global::System.Collections.Immutable.ImmutableArray.CreateBuilder<{Full(element!)}>(count);");
                read.AppendLine("        for (int i = 0; i < count; i++)");
                read.AppendLine($"            items.Add({ReadExpression(element!)});");
                read.AppendLine("        return items.MoveToImmutable();");
            }
            else
            {
                signature = Struct(type, problems, write, out string value);
                read.AppendLine($"        return {value};");
            }

            Methods.AppendLine($"    public static void Write{name}(global::System.IO.BinaryWriter writer, {Full(type)} value)");
            Methods.AppendLine("    {");
            Methods.Append(write);
            Methods.AppendLine("    }");
            Methods.AppendLine();
            Methods.AppendLine($"    public static {Full(type)} Read{name}(global::System.IO.BinaryReader reader)");
            Methods.AppendLine("    {");
            Methods.Append(read);
            Methods.AppendLine("    }");
            Methods.AppendLine();
            _signatures[key] = signature;
            return signature;
        }

        private string Struct(ITypeSymbol type, List<string> problems, StringBuilder write, out string read)
        {
            read = $"default({Full(type)})";
            if (type is not INamedTypeSymbol { TypeKind: TypeKind.Struct } named)
            {
                problems.Add($"{type.ToDisplayString()} is not a struct");
                write.AppendLine("        throw new global::System.NotSupportedException();");
                return "?";
            }

            IMethodSymbol? constructor = FindConstructor(named);
            if (constructor is null)
            {
                if (HasInstanceData(named))
                {
                    problems.Add($"{named.ToDisplayString()} has no public constructor taking its fields");
                    write.AppendLine("        throw new global::System.NotSupportedException();");
                    return "?";
                }

                return named.Name + "()";
            }

            List<string> fields = [];
            List<string> arguments = [];
            foreach (IParameterSymbol parameter in constructor.Parameters)
            {
                IPropertySymbol? property = FindProperty(named, parameter.Name);
                if (property is null)
                {
                    problems.Add($"{named.ToDisplayString()} has no public property for constructor parameter {parameter.Name}");
                    continue;
                }

                if (IsNullableString(parameter.Type))
                    problems.Add($"{named.ToDisplayString()}.{property.Name} is a string?: null would arrive as an empty string");
                fields.Add($"{Field(parameter.Type, problems)} {property.Name}");
                write.AppendLine($"        {WriteStatement(parameter.Type, "value." + property.Name)}");
                arguments.Add(ReadExpression(parameter.Type));
            }

            CheckCoverage(named, constructor, problems);
            read = $"new {Full(type)}({string.Join(", ", arguments)})";
            return $"{named.Name}({string.Join(",", fields)})";
        }

        private string Field(ITypeSymbol type, List<string> problems)
        {
            if (Leaf(type) is { } leaf)
                return leaf.Signature;
            if (type.TypeKind == TypeKind.Enum)
            {
                if (type is not INamedTypeSymbol { EnumUnderlyingType: not null } enumType)
                    return "?";
                return DescribeEnum(enumType);
            }

            return Require(type, problems);
        }

        private string WriteStatement(ITypeSymbol type, string value)
        {
            if (type.SpecialType == SpecialType.System_String)
                return $"{IO}.WriteString(writer, {value});";
            if (Leaf(type) is not null)
                return $"writer.Write({value});";
            if (type is INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } underlying })
                return $"writer.Write(({Full(underlying)}){value});";
            return $"Write{NameOf(type)}(writer, {value});";
        }

        private string ReadExpression(ITypeSymbol type)
        {
            if (Leaf(type) is { } leaf)
                return leaf.Read;
            if (type is INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } underlying })
                return $"({Full(type)}){Leaf(underlying)!.Value.Read}";
            return $"Read{NameOf(type)}(reader)";
        }

        private static (string Signature, string Read)? Leaf(ITypeSymbol type)
        {
            return type.SpecialType switch
            {
                SpecialType.System_Boolean => ("bool", "reader.ReadBoolean()"),
                SpecialType.System_Byte => ("byte", "reader.ReadByte()"),
                SpecialType.System_SByte => ("sbyte", "reader.ReadSByte()"),
                SpecialType.System_Int16 => ("short", "reader.ReadInt16()"),
                SpecialType.System_UInt16 => ("ushort", "reader.ReadUInt16()"),
                SpecialType.System_Int32 => ("int", "reader.ReadInt32()"),
                SpecialType.System_UInt32 => ("uint", "reader.ReadUInt32()"),
                SpecialType.System_Int64 => ("long", "reader.ReadInt64()"),
                SpecialType.System_UInt64 => ("ulong", "reader.ReadUInt64()"),
                SpecialType.System_Single => ("float", "reader.ReadSingle()"),
                SpecialType.System_Double => ("double", "reader.ReadDouble()"),
                SpecialType.System_Decimal => ("decimal", "reader.ReadDecimal()"),
                SpecialType.System_String => ("string", $"{IO}.ReadString(reader)"),
                _ => null,
            };
        }

        private static bool IsNullableString(ITypeSymbol type)
        {
            if (type.SpecialType != SpecialType.System_String)
                return false;
            return type.NullableAnnotation == NullableAnnotation.Annotated;
        }

        private static bool IsImmutableArray(ITypeSymbol type, out ITypeSymbol? element)
        {
            element = null;
            if (type is not INamedTypeSymbol { IsGenericType: true } named)
                return false;
            if (named.OriginalDefinition.ToDisplayString() != "System.Collections.Immutable.ImmutableArray<T>")
                return false;
            element = named.TypeArguments[0];
            return true;
        }

        private static IMethodSymbol? FindConstructor(INamedTypeSymbol type)
        {
            IMethodSymbol? widest = null;
            foreach (IMethodSymbol constructor in type.InstanceConstructors)
            {
                if (constructor.DeclaredAccessibility != Accessibility.Public)
                    continue;
                if (constructor.Parameters.Length == 0)
                    continue;
                if (widest is null || constructor.Parameters.Length > widest.Parameters.Length)
                    widest = constructor;
            }

            return widest;
        }

        private static IPropertySymbol? FindProperty(INamedTypeSymbol type, string parameter)
        {
            foreach (ISymbol member in type.GetMembers())
            {
                if (member is not IPropertySymbol { DeclaredAccessibility: Accessibility.Public, IsStatic: false } property)
                    continue;
                if (string.Equals(property.Name, parameter, StringComparison.OrdinalIgnoreCase))
                    return property;
            }

            return null;
        }

        private string Reserve(ITypeSymbol type)
        {
            string key = Key(type);
            if (_names.TryGetValue(key, out string? reserved))
                return reserved;
            StringBuilder name = new();
            foreach (char c in type.ToDisplayString())
            {
                name.Append(char.IsLetterOrDigit(c) ? c : '_');
            }
            string candidate = name.ToString();
            int suffix = 2;
            while (!_taken.Add(candidate))
            {
                candidate = name.ToString() + suffix;
                suffix++;
            }

            _names[key] = candidate;
            return candidate;
        }

        private static string Key(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

        private static string Full(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }
}
