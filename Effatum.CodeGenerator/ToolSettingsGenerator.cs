using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Effatum.CodeGenerator;

/// <summary>
/// Implements IToolSettings for each class marked [ToolSettings]: a row view model per member marked with a setting
/// attribute (Client/Editor/ToolSettings/SettingAttributes.cs), in declaration order, and a Refresh that keeps them in
/// step. The output is mod script code: C# 6 and whitelisted members only.
/// </summary>
[Generator]
public sealed class ToolSettingsGenerator : IIncrementalGenerator
{
    const string NS = "BuildersToolkit.Client.Editor.ToolSettings.";
    const string ROWS = "global::BuildersToolkit.Client.ViewModel.Editor.ToolSettings.";

    static readonly DiagnosticDescriptor BadMember = new(
        "EFFTS001", "Unsupported tool setting", "{0}", "EffatumToolSettings", DiagnosticSeverity.Error, true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var classes = context.SyntaxProvider.ForAttributeWithMetadataName(
            NS + "ToolSettingsAttribute",
            static (node, _) => node is Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax,
            static (ctx, _) => (INamedTypeSymbol)ctx.TargetSymbol);
        context.RegisterSourceOutput(classes, static (spc, type) => Generate(spc, type));
    }

    sealed class Row
    {
        public string Kind;
        public string Field;
        public string Value;
        public ISymbol Member;
        public string Label;
        public string Tooltip;
        public string VisibleWhen;
        public string EnabledWhen;
        public string LabelFrom;
        public string YEnabledWhen;
        public string MethodFrom;
        public string StepsFrom;
        public string BlocksFrom;
        public bool IsDanger;
        public bool SingleLine;
        public bool IsLong;
        public string[] Items;
        public string ItemsFrom;
        public string[] EnumValues;
        public string ValueType;
        public double? Minimum;
        public double? Maximum;
        public double? Increment;
        public double? MaxLength;
    }

    static void Generate(SourceProductionContext spc, INamedTypeSymbol type)
    {
        var members = type.GetMembers()
            .Where(m => m.Locations.Length > 0 && m.Locations[0].IsInSource)
            .OrderBy(m => m.Locations[0].SourceTree?.FilePath, StringComparer.Ordinal)
            .ThenBy(m => m.Locations[0].SourceSpan.Start)
            .ToList();
        var rows = new List<Row>();
        foreach (ISymbol member in members)
        {
            foreach (AttributeData attribute in member.GetAttributes())
            {
                string name = attribute.AttributeClass?.ToDisplayString();
                if (name == NS + "SectionAttribute")
                    rows.Add(new Row
                    {
                        Kind = "Section",
                        Member = member,
                        Label = attribute.ConstructorArguments.Length > 0 ? attribute.ConstructorArguments[0].Value as string : "",
                        VisibleWhen = Named(attribute, "VisibleWhen")
                    });
            }
            foreach (AttributeData attribute in member.GetAttributes())
            {
                string name = attribute.AttributeClass?.ToDisplayString();
                if (name == null || !name.StartsWith(NS, StringComparison.Ordinal) || !name.EndsWith("Attribute"))
                    continue;
                string kind = name.Substring(NS.Length, name.Length - NS.Length - "Attribute".Length);
                if (kind != "Toggle" && kind != "Choice" && kind != "Number" && kind != "Cells" && kind != "Button" &&
                    kind != "TextBox" && kind != "Color" && kind != "Gradient" &&
                    kind != "Pattern" && kind != "Direction" && kind != "Block")
                    continue;
                var row = new Row
                {
                    Kind = kind,
                    Member = member,
                    Label = attribute.ConstructorArguments.Length > 0 ? attribute.ConstructorArguments[0].Value as string : null,
                    Tooltip = Named(attribute, "Tooltip"),
                    VisibleWhen = Named(attribute, "VisibleWhen"),
                    EnabledWhen = Named(attribute, "EnabledWhen"),
                    LabelFrom = Named(attribute, "LabelFrom"),
                    YEnabledWhen = Named(attribute, "YEnabledWhen"),
                    MethodFrom = Named(attribute, "MethodFrom"),
                    StepsFrom = Named(attribute, "StepsFrom"),
                    BlocksFrom = Named(attribute, "BlocksFrom"),
                    IsDanger = attribute.NamedArguments.Any(a => a.Key == "IsDanger" && a.Value.Value is true),
                    SingleLine = attribute.NamedArguments.Any(a => a.Key == "SingleLine" && a.Value.Value is true),
                    IsLong = attribute.NamedArguments.Any(a => a.Key == "IsLong" && a.Value.Value is true),
                    ItemsFrom = Named(attribute, "ItemsFrom"),
                    Items = NamedArray(attribute, "Items"),
                    Minimum = NamedDouble(attribute, "Minimum"),
                    Maximum = NamedDouble(attribute, "Maximum"),
                    Increment = NamedDouble(attribute, "Increment"),
                    MaxLength = NamedDouble(attribute, "MaxLength")
                };
                string error = Check(row);
                if (error != null)
                {
                    spc.ReportDiagnostic(Diagnostic.Create(BadMember, member.Locations[0], error));
                    continue;
                }
                rows.Add(row);
            }
        }
        for (int i = 0; i < rows.Count; i++)
        {
            rows[i].Field = "__row" + i;
            rows[i].Value = "__value" + i;
        }
        spc.AddSource(type.ToDisplayString().Replace('<', '_').Replace('>', '_') + ".ToolSettings.g.cs", Write(type, rows));
    }

    // The member's type fits the row; fills in what the row needs from it.
    static string Check(Row row)
    {
        string where = row.Member.ContainingType.Name + "." + row.Member.Name;
        if (row.Kind == "Button")
        {
            var method = row.Member as IMethodSymbol;
            return method == null || method.Parameters.Length != 0
                ? "[Button] " + where + " must be a method without parameters"
                : null;
        }
        var property = row.Member as IPropertySymbol;
        if (property == null || property.GetMethod == null)
            return "[" + row.Kind + "] " + where + " must be a readable property";
        bool writable = property.SetMethod != null;
        ITypeSymbol type = property.Type;
        row.ValueType = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        switch (row.Kind)
        {
            case "Toggle":
                return type.SpecialType == SpecialType.System_Boolean && writable ? null : "[Toggle] " + where + " must be a bool property with a setter";
            case "TextBox":
                return type.SpecialType == SpecialType.System_String && writable ? null : "[TextBox] " + where + " must be a string property with a setter";
            case "Number":
                return writable && (type.SpecialType == SpecialType.System_Int32 || type.SpecialType == SpecialType.System_Single ||
                                    type.SpecialType == SpecialType.System_Double)
                    ? null
                    : "[Number] " + where + " must be an int, float or double property with a setter";
            case "Cells":
                return writable && type.ToDisplayString() == "VRageMath.Vector3I" ? null : "[Cells] " + where + " must be a Vector3I property with a setter";
            case "Block":
                return writable && row.BlocksFrom != null && type.ToDisplayString() == "Sandbox.Definitions.MyCubeBlockDefinition"
                    ? null
                    : "[Block] " + where + " must be a MyCubeBlockDefinition property with a setter, and needs BlocksFrom";
            case "Color":
                return writable && type.ToDisplayString() == "VRageMath.Color" ? null : "[Color] " + where + " must be a Color property with a setter";
            case "Pattern":
                return type.ToDisplayString() == "BuildersToolkit.Common.Editing.PatternImage" ? null : "[Pattern] " + where + " must be a PatternImage property";
            case "Direction":
                return writable && type.ToDisplayString() == "BuildersToolkit.Common.Editing.SphereAngles" ? null : "[Direction] " + where + " must be a SphereAngles property with a setter";
            case "Gradient":
                return writable && type.ToDisplayString() == "BuildersToolkit.Common.Editing.ColorRamp" ? null : "[Gradient] " + where + " must be a ColorRamp property with a setter";
            case "Choice":
                if (!writable)
                    return "[Choice] " + where + " must have a setter";
                if (type.TypeKind == TypeKind.Enum)
                {
                    var fields = type.GetMembers().OfType<IFieldSymbol>().Where(f => f.IsConst).ToList();
                    row.EnumValues = fields.Select(f => row.ValueType + "." + f.Name).ToArray();
                    if (row.Items == null && row.ItemsFrom == null)
                        row.Items = fields.Select(f => Words(f.Name)).ToArray();
                    return null;
                }
                if (type.SpecialType != SpecialType.System_Int32)
                    return "[Choice] " + where + " must be an int or enum property";
                return row.Items == null && row.ItemsFrom == null ? "[Choice] " + where + " needs Items or ItemsFrom" : null;
        }
        return null;
    }

    static string Write(INamedTypeSymbol type, List<Row> rows)
    {
        var b = new StringBuilder();
        b.AppendLine("// <auto-generated/>");
        bool hasNamespace = !type.ContainingNamespace.IsGlobalNamespace;
        if (hasNamespace)
            b.Append("namespace ").AppendLine(type.ContainingNamespace.ToDisplayString()).AppendLine("{");
        b.Append("    partial class ").Append(type.Name).AppendLine(" : global::BuildersToolkit.Client.Editor.ToolSettings.IToolSettings");
        b.AppendLine("    {");
        b.AppendLine("        global::System.Collections.Generic.List<" + ROWS + "SettingRowViewModel> __rows;");
        b.AppendLine("        bool __shown;");
        foreach (Row row in rows)
        {
            b.AppendLine("        readonly " + ROWS + row.Kind + "RowViewModel " + row.Field + " = new " + ROWS + row.Kind + "RowViewModel();");
            string valueType = ValueField(row);
            if (valueType != null)
                b.AppendLine("        " + valueType + " " + row.Value + ";");
            if (row.EnumValues != null)
                b.AppendLine("        static readonly " + row.ValueType + "[] " + row.Value + "_values = { " + string.Join(", ", row.EnumValues) + " };");
        }
        b.AppendLine();
        b.AppendLine("        public global::System.Collections.Generic.IReadOnlyList<" + ROWS + "SettingRowViewModel> Rows");
        b.AppendLine("        {");
        b.AppendLine("            get");
        b.AppendLine("            {");
        b.AppendLine("                if (__rows != null)");
        b.AppendLine("                    return __rows;");
        b.AppendLine("                __rows = new global::System.Collections.Generic.List<" + ROWS + "SettingRowViewModel>();");
        foreach (Row row in rows)
        {
            if (row.Label != null)
                b.AppendLine("                " + row.Field + ".Label = " + Literal(row.Label) + ";");
            if (row.Tooltip != null)
                b.AppendLine("                " + row.Field + ".Tooltip = " + Literal(row.Tooltip) + ";");
            if (row.Kind == "Button")
                b.AppendLine("                " + row.Field + ".Command = new global::Acrux.Core.Input.DelegateCommand(_ => " + row.Member.Name + "());");
            if (row.Kind == "Choice" && row.Items != null && row.ItemsFrom == null)
                b.AppendLine("                " + row.Field + ".Items = new string[] { " + string.Join(", ", row.Items.Select(Literal)) + " };");
            if (row.Kind == "TextBox" && row.MaxLength.HasValue)
                b.AppendLine("                " + row.Field + ".MaxLength = " + Number(row.MaxLength.Value) + ";");
            if (row.IsLong)
                b.AppendLine("                " + row.Field + ".IsLong = true;");
            if (row.SingleLine)
                b.AppendLine("                " + row.Field + ".AcceptsReturn = false;");
            if (row.Kind == "Number")
            {
                if (row.Minimum.HasValue)
                    b.AppendLine("                " + row.Field + ".Minimum = " + Number(row.Minimum.Value) + ";");
                if (row.Maximum.HasValue)
                    b.AppendLine("                " + row.Field + ".Maximum = " + Number(row.Maximum.Value) + ";");
                if (row.Increment.HasValue)
                    b.AppendLine("                " + row.Field + ".Increment = " + Number(row.Increment.Value) + ";");
            }
            b.AppendLine("                __rows.Add(" + row.Field + ");");
        }
        b.AppendLine("                return __rows;");
        b.AppendLine("            }");
        b.AppendLine("        }");
        b.AppendLine();
        b.AppendLine("        partial void OnRefresh();");
        b.AppendLine();
        b.AppendLine("        public void Refresh()");
        b.AppendLine("        {");
        b.AppendLine("            if (__rows == null)");
        b.AppendLine("                return;");
        b.AppendLine("            if (__shown)");
        b.AppendLine("            {");
        foreach (Row row in rows)
            WriteEdit(b, row);
        b.AppendLine("            }");
        b.AppendLine("            OnRefresh();");
        foreach (Row row in rows)
            WriteShow(b, row);
        b.AppendLine("            __shown = true;");
        b.AppendLine("        }");
        b.AppendLine("    }");
        if (hasNamespace)
            b.AppendLine("}");
        return b.ToString();
    }

    static string ValueField(Row row)
    {
        switch (row.Kind)
        {
            case "Toggle": return "bool";
            case "Choice": return "int";
            case "Number": return "double";
            case "Cells": return "global::VRageMath.Vector3I";
            case "TextBox": return "string";
            case "Color": return "global::VRageMath.Color";
            case "Block": return "global::Sandbox.Definitions.MyCubeBlockDefinition";
            case "Direction": return "global::BuildersToolkit.Common.Editing.SphereAngles";
            case "Gradient": return "global::BuildersToolkit.Common.Editing.ColorRamp";
            default: return null;
        }
    }

    // What the player changed in the row since it was last shown goes to the member.
    static void WriteEdit(StringBuilder b, Row row)
    {
        string f = row.Field, v = row.Value, m = row.Member.Name;
        const string I = "                ";
        switch (row.Kind)
        {
            case "Block":
                b.AppendLine(I + "if (" + f + ".Block != " + v + ") " + m + " = " + f + ".Block;");
                break;
            case "Color":
                b.AppendLine(I + "if (" + f + ".Color != " + v + ") " + m + " = " + f + ".Color;");
                break;
            case "Direction":
                b.AppendLine(I + "if ((" + f + ".Azimuth != " + v + ".Azimuth || " + f + ".Elevation != " + v + ".Elevation) && !double.IsNaN(" + f + ".Azimuth + " + f + ".Elevation))");
                b.AppendLine(I + "    " + m + " = new global::BuildersToolkit.Common.Editing.SphereAngles((int)global::System.Math.Round(" + f + ".Azimuth), (int)global::System.Math.Round(" + f + ".Elevation));");
                break;
            case "Gradient":
                b.AppendLine(I + "if (" + f + ".Ramp != " + v + ") " + m + " = " + f + ".Ramp;");
                break;
            case "Toggle":
                b.AppendLine(I + "if (" + f + ".IsChecked != " + v + ") " + m + " = " + f + ".IsChecked;");
                break;
            case "TextBox":
                b.AppendLine(I + "if (" + f + ".Text != " + v + ") " + m + " = " + f + ".Text ?? string.Empty;");
                break;
            case "Number":
                string number = row.ValueType == "int"
                    ? "(int)global::System.Math.Round(" + f + ".Value)"
                    : row.ValueType == "float" ? "(float)" + f + ".Value" : f + ".Value";
                b.AppendLine(I + "if (" + f + ".Value != " + v + " && !double.IsNaN(" + f + ".Value)) " + m + " = " + number + ";");
                break;
            case "Cells":
                b.AppendLine(I + "if (" + f + ".X != " + v + ".X || " + f + ".Y != " + v + ".Y || " + f + ".Z != " + v + ".Z)");
                b.AppendLine(I + "    " + m + " = new global::VRageMath.Vector3I((int)global::System.Math.Round(" + f + ".X), (int)global::System.Math.Round(" + f +
                             ".Y), (int)global::System.Math.Round(" + f + ".Z));");
                break;
            case "Choice":
                if (row.EnumValues != null)
                    b.AppendLine(I + "if (" + f + ".SelectedIndex != " + v + " && " + f + ".SelectedIndex >= 0 && " + f + ".SelectedIndex < " + v +
                                 "_values.Length) " + m + " = " + v + "_values[" + f + ".SelectedIndex];");
                else
                    b.AppendLine(I + "if (" + f + ".SelectedIndex != " + v + " && " + f + ".SelectedIndex >= 0) " + m + " = " + f + ".SelectedIndex;");
                break;
        }
    }

    // The member's current value, and the row's conditions, shown.
    static void WriteShow(StringBuilder b, Row row)
    {
        string f = row.Field, v = row.Value, m = row.Member.Name;
        const string I = "            ";
        switch (row.Kind)
        {
            case "Toggle":
                b.AppendLine(I + "if (!__shown || " + m + " != " + v + ") { " + v + " = " + m + "; " + f + ".IsChecked = " + v + "; }");
                if (row.IsDanger)
                    b.AppendLine(I + f + ".IsDanger = " + v + ";");
                break;
            case "Number":
                b.AppendLine(I + "if (!__shown || " + m + " != " + v + ") { " + v + " = " + m + "; " + f + ".Value = " + v + "; }");
                break;
            case "Cells":
                b.AppendLine(I + "if (!__shown || " + m + " != " + v + ") { " + v + " = " + m + "; " + f + ".X = " + v + ".X; " + f + ".Y = " + v + ".Y; " +
                             f + ".Z = " + v + ".Z; }");
                break;
            case "Block":
                b.AppendLine(I + "if (!object.ReferenceEquals(" + f + ".Blocks, " + row.BlocksFrom + ")) " + f + ".Blocks = " + row.BlocksFrom + ";");
                b.AppendLine(I + "if (!__shown || " + m + " != " + v + ") { " + v + " = " + m + "; " + f + ".Block = " + v + "; }");
                break;
            case "Color":
                b.AppendLine(I + "if (!__shown || " + m + " != " + v + ") { " + v + " = " + m + "; " + f + ".Color = " + v + "; }");
                break;
            case "Pattern":
                b.AppendLine(I + f + ".Image = " + m + ";");
                break;
            case "Direction":
                b.AppendLine(I + "if (!__shown || !" + m + ".Equals(" + v + ")) { " + v + " = " + m + "; " + f + ".Azimuth = " + v + ".Azimuth; " + f + ".Elevation = " + v + ".Elevation; }");
                break;
            case "Gradient":
                b.AppendLine(I + "if (!__shown || " + m + " != " + v + ") { " + v + " = " + m + "; " + f + ".Ramp = " + v + "; }");
                if (row.MethodFrom != null)
                    b.AppendLine(I + f + ".Method = " + row.MethodFrom + ";");
                if (row.StepsFrom != null)
                    b.AppendLine(I + f + ".Steps = " + row.StepsFrom + ";");
                break;
            case "TextBox":
                b.AppendLine(I + "if (!__shown || " + m + " != " + v + ") { " + v + " = " + m + "; " + f + ".Text = " + v + "; }");
                break;
            case "Choice":
                if (row.ItemsFrom != null)
                    b.AppendLine(I + "if (!object.ReferenceEquals(" + f + ".Items, " + row.ItemsFrom + ")) { " + f + ".Items = " + row.ItemsFrom + "; " + f + ".SelectedIndex = " + (row.EnumValues != null ? v : m) + "; }");
                if (row.EnumValues != null)
                {
                    b.AppendLine(I + "{");
                    b.AppendLine(I + "    int index = -1;");
                    b.AppendLine(I + "    for (int i = 0; i < " + v + "_values.Length; i++)");
                    b.AppendLine(I + "        if (" + v + "_values[i] == " + m + ") { index = i; break; }");
                    b.AppendLine(I + "    if (!__shown || index != " + v + ") { " + v + " = index; " + f + ".SelectedIndex = index; }");
                    b.AppendLine(I + "}");
                }
                else
                    b.AppendLine(I + "if (!__shown || " + m + " != " + v + ") { " + v + " = " + m + "; " + f + ".SelectedIndex = " + v + "; }");
                break;
        }
        if (row.VisibleWhen != null)
            b.AppendLine(I + f + ".IsVisible = " + row.VisibleWhen + ";");
        if (row.EnabledWhen != null)
            b.AppendLine(I + f + ".IsEnabled = " + row.EnabledWhen + ";");
        if (row.LabelFrom != null)
            b.AppendLine(I + f + ".Label = " + row.LabelFrom + ";");
        if (row.YEnabledWhen != null)
            b.AppendLine(I + f + ".IsYEnabled = " + row.YEnabledWhen + ";");
    }

    static string Named(AttributeData attribute, string name)
    {
        foreach (var pair in attribute.NamedArguments)
            if (pair.Key == name)
                return pair.Value.Value as string;
        return null;
    }

    static string[] NamedArray(AttributeData attribute, string name)
    {
        foreach (var pair in attribute.NamedArguments)
            if (pair.Key == name && pair.Value.Kind == TypedConstantKind.Array)
                return pair.Value.Values.Select(v => v.Value as string ?? "").ToArray();
        return null;
    }

    static double? NamedDouble(AttributeData attribute, string name)
    {
        foreach (var pair in attribute.NamedArguments)
            if (pair.Key == name && pair.Value.Value != null)
                return Convert.ToDouble(pair.Value.Value);
        return null;
    }

    static string Literal(string text) => SymbolDisplay.FormatLiteral(text, true);

    static string Number(double value) => value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    // "SeparateXyz" -> "Separate Xyz".
    static string Words(string identifier)
    {
        var b = new StringBuilder();
        for (int i = 0; i < identifier.Length; i++)
        {
            if (i > 0 && char.IsUpper(identifier[i]) && !char.IsUpper(identifier[i - 1]))
                b.Append(' ');
            b.Append(identifier[i] == '_' ? ' ' : identifier[i]);
        }
        return b.ToString();
    }
}
