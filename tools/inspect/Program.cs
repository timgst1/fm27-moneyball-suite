// Listet Typen + Member aus .NET-Assemblies (z. B. BepInEx-Interop) per Metadaten, ohne sie zu laden.
// Aufruf: dotnet run -- <dll> <typ-filter-regex> [member-filter-regex]
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

var dll = args[0];
var typeFilter = new Regex(args[1], RegexOptions.IgnoreCase);
var memberFilter = args.Length > 2 ? new Regex(args[2], RegexOptions.IgnoreCase) : null;

using var fs = File.OpenRead(dll);
using var pe = new PEReader(fs);
var md = pe.GetMetadataReader();
var prov = new SigProvider(md);

foreach (var th in md.TypeDefinitions)
{
    var t = md.GetTypeDefinition(th);
    var ns = md.GetString(t.Namespace);
    var name = md.GetString(t.Name);
    var full = string.IsNullOrEmpty(ns) ? name : ns + "." + name;
    if (!typeFilter.IsMatch(full)) continue;
    var baseType = t.BaseType.IsNil ? "" : " : " + prov.Name(t.BaseType);
    Console.WriteLine($"type {full}{baseType}");
    foreach (var fh in t.GetFields())
    {
        var f = md.GetFieldDefinition(fh);
        var fn = md.GetString(f.Name);
        if (memberFilter != null && !memberFilter.IsMatch(fn)) continue;
        var static_ = (f.Attributes & FieldAttributes.Static) != 0 ? "static " : "";
        if (full.Contains("StylePropertyId") && f.GetDefaultValue() is var dv && !dv.IsNil)
        {
            var blob = md.GetBlobReader(md.GetConstant(dv).Value);
            Console.WriteLine($"  const {fn} = {blob.ReadInt32()}");
            continue;
        }
        Console.WriteLine($"  field {static_}{f.DecodeSignature(prov, null)} {fn}");
    }
    foreach (var mh in t.GetMethods())
    {
        var m = md.GetMethodDefinition(mh);
        var mn = md.GetString(m.Name);
        if (memberFilter != null && !memberFilter.IsMatch(mn)) continue;
        if (mn.StartsWith("NativeMethodInfoPtr") || mn.StartsWith("NativeFieldInfoPtr")) continue;
        var sig = m.DecodeSignature(prov, null);
        var static_ = (m.Attributes & MethodAttributes.Static) != 0 ? "static " : "";
        Console.WriteLine($"  method {static_}{sig.ReturnType} {mn}({string.Join(", ", sig.ParameterTypes)})");
    }
}

class SigProvider : ISignatureTypeProvider<string, object?>
{
    readonly MetadataReader md;
    public SigProvider(MetadataReader md) => this.md = md;
    public string Name(EntityHandle h) => h.Kind switch
    {
        HandleKind.TypeDefinition => md.GetString(md.GetTypeDefinition((TypeDefinitionHandle)h).Name),
        HandleKind.TypeReference => md.GetString(md.GetTypeReference((TypeReferenceHandle)h).Name),
        HandleKind.TypeSpecification => "spec",
        _ => "?"
    };
    public string GetArrayType(string e, ArrayShape s) => e + "[,]";
    public string GetByReferenceType(string e) => "ref " + e;
    public string GetFunctionPointerType(MethodSignature<string> s) => "fnptr";
    public string GetGenericInstantiation(string g, System.Collections.Immutable.ImmutableArray<string> a) => $"{g}<{string.Join(",", a)}>";
    public string GetGenericMethodParameter(object? c, int i) => "!!" + i;
    public string GetGenericTypeParameter(object? c, int i) => "!" + i;
    public string GetModifiedType(string m, string u, bool r) => u;
    public string GetPinnedType(string e) => e;
    public string GetPointerType(string e) => e + "*";
    public string GetPrimitiveType(PrimitiveTypeCode t) => t.ToString();
    public string GetSZArrayType(string e) => e + "[]";
    public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) => r.GetString(r.GetTypeDefinition(h).Name);
    public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k) => r.GetString(r.GetTypeReference(h).Name);
    public string GetTypeFromSpecification(MetadataReader r, object? c, TypeSpecificationHandle h, byte k) => "spec";
}
