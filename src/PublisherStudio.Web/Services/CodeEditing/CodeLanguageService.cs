using PublisherStudio.BusinessObjects;

namespace PublisherStudio.Services.CodeEditing;

/// <summary>
/// Coordinates code language behavior for the application, centralizing the workflow, policy, and diagnostics needed by its callers.
/// </summary>
public sealed class CodeLanguageService : ICodeLanguageService
{
    /// <summary>Reports failures without recording request or document contents.</summary>
    private readonly ILogger<CodeLanguageService> diagnosticLogger;
    /// <summary>
    /// Stores the in-memory profiles collection maintained internally by <see cref="CodeLanguageService"/> for its current workflow state.
    /// </summary>
    private readonly IReadOnlyList<CodeLanguageProfile> _profiles;
    /// <summary>
    /// Stores the in-memory by identifier collection maintained internally by <see cref="CodeLanguageService"/> for its current workflow state.
    /// </summary>
    private readonly IReadOnlyDictionary<string, CodeLanguageProfile> _byId;

    /// <summary>
    /// Initializes a new <see cref="CodeLanguageService"/> instance and captures the dependencies or initial state required by its code language workflow.
    /// </summary>
    public CodeLanguageService(ILogger<CodeLanguageService> diagnosticLogger)
    {
        this.diagnosticLogger = diagnosticLogger;
        _profiles = BuildProfiles();
        _byId = _profiles.ToDictionary(profile => profile.Id, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Retrieves profiles as part of the code language service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <returns>The collection produced by the operation.</returns>
    public IReadOnlyList<CodeLanguageProfile> GetProfiles() {
    try
    {
        return _profiles;
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("CodeLanguageService.GetProfiles failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}
    /// <summary>
    /// Performs get as part of the code language service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="languageId">Identifier of the language to use for this operation.</param>
    /// <returns>The code language profile produced by the operation.</returns>
    public CodeLanguageProfile Get(string languageId) {
    try
    {
        return _byId.GetValueOrDefault(languageId ?? string.Empty) ?? _byId["text"];
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("CodeLanguageService.Get failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Performs detect as part of the code language service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="fileNameOrExtension">File name or extension value supplied to the code language operation and used when producing its result.</param>
    /// <param name="content">Content value supplied to the code language operation and used when producing its result.</param>
    /// <returns>The code language profile produced by the operation.</returns>
    public CodeLanguageProfile Detect(string fileNameOrExtension, string? content = null)
    {
    try
    {
            var extension = Path.GetExtension(fileNameOrExtension ?? string.Empty);
            if (string.IsNullOrWhiteSpace(extension) && (fileNameOrExtension ?? string.Empty).StartsWith('.')) extension = fileNameOrExtension;
            var profile = _profiles.FirstOrDefault(candidate => candidate.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase));
            if (profile is not null) return profile;
            var sample = content ?? string.Empty;
            if (sample.Contains("using System;", StringComparison.Ordinal) || sample.Contains("namespace ", StringComparison.Ordinal)) return Get("csharp");
            if (sample.Contains("function ", StringComparison.Ordinal) || sample.Contains("const ", StringComparison.Ordinal)) return Get("javascript");
            if (sample.Contains("$fn", StringComparison.Ordinal) || sample.Contains("linear_extrude", StringComparison.Ordinal)) return Get("openscad");
            return Get("text");
    
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("CodeLanguageService.Detect failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Builds profiles as part of the code language service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <returns>The collection produced by the operation.</returns>
    private IReadOnlyList<CodeLanguageProfile> BuildProfiles() {
    try
    {
        return new List<CodeLanguageProfile>
    {
        Profile("text", "Plain text", [], "", "", "", [], false, false),
        Profile("csharp", "C#", [".cs", ".razor", ".cshtml"], "//", "/*", "*/", ["class","interface","record","public","private","protected","internal","static","sealed","abstract","async","await","using","namespace","new","return","if","else","switch","case","for","foreach","while","try","catch","finally","throw","var","string","int","double","bool","null","true","false"], true, false),
        Profile("javascript", "JavaScript", [".js", ".mjs", ".cjs"], "//", "/*", "*/", ["const","let","var","function","class","extends","async","await","return","if","else","switch","case","for","while","try","catch","finally","throw","new","import","export","from","true","false","null","undefined"], true, false),
        Profile("typescript", "TypeScript", [".ts", ".tsx"], "//", "/*", "*/", ["interface","type","enum","namespace","implements","public","private","protected","readonly","const","let","class","function","async","await","return","import","export","from"], true, false),
        Profile("html", "HTML / Razor markup", [".html", ".htm", ".razor"], "", "<!--", "-->", ["html","head","body","script","style","div","section","article","template","component"], false, false),
        Profile("xml", "XML", [".xml", ".xaml", ".svg", ".csproj", ".props", ".targets"], "", "<!--", "-->", [], false, false),
        Profile("css", "CSS / SCSS", [".css", ".scss", ".sass", ".less"], "//", "/*", "*/", ["@media","@supports","@keyframes","display","position","transform","animation","color","background","grid","flex"], true, false),
        Profile("json", "JSON", [".json", ".jsonc"], "//", "/*", "*/", ["true","false","null"], true, false),
        Profile("yaml", "YAML", [".yaml", ".yml"], "#", "", "", ["true","false","null"], false, true),
        Profile("markdown", "Markdown", [".md", ".markdown"], "", "<!--", "-->", [], false, false),
        Profile("sql", "SQL", [".sql"], "--", "/*", "*/", ["select","from","where","join","inner","left","right","group","order","by","insert","update","delete","create","alter","drop","table","view","procedure","function","as","and","or","not","null"], false, false),
        Profile("python", "Python", [".py", ".pyw"], "#", "\"\"\"", "\"\"\"", ["def","class","async","await","return","yield","if","elif","else","for","while","try","except","finally","raise","import","from","as","with","lambda","True","False","None"], false, true),
        Profile("powershell", "PowerShell", [".ps1", ".psm1", ".psd1"], "#", "<#", "#>", ["function","param","begin","process","end","if","elseif","else","foreach","while","switch","try","catch","finally","throw","return","class","enum"], true, false),
        Profile("bash", "Shell / Bash", [".sh", ".bash", ".zsh"], "#", "", "", ["if","then","else","elif","fi","for","while","do","done","case","esac","function","return","local","export"], false, false),
        Profile("cpp", "C / C++", [".c", ".h", ".cpp", ".hpp", ".cc"], "//", "/*", "*/", ["class","struct","namespace","template","typename","public","private","protected","virtual","override","const","constexpr","auto","return","if","else","switch","for","while","try","catch","throw","new","delete","nullptr"], true, false),
        Profile("java", "Java / Kotlin", [".java", ".kt", ".kts"], "//", "/*", "*/", ["class","interface","enum","object","fun","val","var","public","private","protected","internal","static","final","abstract","return","if","else","when","switch","for","while","try","catch","finally","throw","new","null","true","false"], true, false),
        Profile("rust", "Rust", [".rs"], "//", "/*", "*/", ["fn","struct","enum","trait","impl","pub","crate","mod","use","let","mut","const","static","async","await","move","return","if","else","match","for","while","loop","true","false"], true, false),
        Profile("go", "Go", [".go"], "//", "/*", "*/", ["package","import","func","type","struct","interface","var","const","go","defer","return","if","else","switch","select","case","for","range","map","chan","true","false","nil"], true, false),
        Profile("php", "PHP", [".php", ".phtml"], "//", "/*", "*/", ["class","interface","trait","function","public","private","protected","static","final","abstract","namespace","use","return","if","else","switch","foreach","while","try","catch","finally","throw","new","true","false","null"], true, false),
        Profile("ruby", "Ruby", [".rb", ".rake"], "#", "=begin", "=end", ["class","module","def","end","do","if","elsif","else","unless","case","when","while","until","for","begin","rescue","ensure","raise","return","yield","true","false","nil"], false, true),
        Profile("swift", "Swift", [".swift"], "//", "/*", "*/", ["class","struct","enum","protocol","extension","func","var","let","public","private","internal","open","static","override","async","await","throws","return","if","else","switch","case","for","while","guard","defer","true","false","nil"], true, false),
        Profile("openscad", "OpenSCAD", [".scad"], "//", "/*", "*/", ["module","function","let","for","intersection_for","if","else","each","include","use","cube","sphere","cylinder","polyhedron","square","circle","polygon","text","translate","rotate","scale","resize","mirror","multmatrix","color","offset","minkowski","hull","union","difference","intersection","render","linear_extrude","rotate_extrude","projection","import","surface","children","true","false","undef"], true, false)
    }.AsReadOnly();
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("CodeLanguageService.BuildProfiles failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Performs profile as part of the code language service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <param name="name">Name value supplied to the code language operation and used when producing its result.</param>
    /// <param name="extensions">Extensions value supplied to the code language operation and used when producing its result.</param>
    /// <param name="line">Line value supplied to the code language operation and used when producing its result.</param>
    /// <param name="blockStart">Block start value supplied to the code language operation and used when producing its result.</param>
    /// <param name="blockEnd">Block end value supplied to the code language operation and used when producing its result.</param>
    /// <param name="keywords">Keywords value supplied to the code language operation and used when producing its result.</param>
    /// <param name="braces">Value indicating whether braces should apply to this operation.</param>
    /// <param name="indentation">Value indicating whether indentation should apply to this operation.</param>
    /// <returns>The code language profile produced by the operation.</returns>
    private CodeLanguageProfile Profile(string id, string name, List<string> extensions, string line, string blockStart, string blockEnd, List<string> keywords, bool braces, bool indentation) {
    try
    {
        return new() { Id = id, DisplayName = name, Extensions = extensions, LineComment = line, BlockCommentStart = blockStart, BlockCommentEnd = blockEnd, Keywords = keywords, UsesBraces = braces, UsesIndentation = indentation };
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("CodeLanguageService.Profile failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}
}
