"""
Static checks that stand in for a compiler while no .NET SDK is available.
They cannot prove the code compiles; they catch the typical slips: unbalanced brackets, references to members
or error codes that do not exist, unknown namespaces, wrong InlineData arity, Arabic letter variants in Persian text, ...
"""
import re, sys, pathlib, collections
import xml.etree.ElementTree as ET

ROOT = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else pathlib.Path(__file__).resolve().parents[1]
cs_files = sorted(p for p in ROOT.rglob("*.cs") if "/obj/" not in p.as_posix() and "/bin/" not in p.as_posix())
failures = []

def report(ok, name, detail=""):
    print(("PASS  " if ok else "FAIL  ") + name + (("\n      " + detail.replace("\n", "\n      ")) if detail and not ok else ""))
    if not ok:
        failures.append(name)

# ---------------------------------------------------------------- scanner
def strip_code(src):
    """Removes comments, string and char literals (interpolation-aware). Keeps newlines."""
    out, i, n = [], 0, len(src)
    def skip_regular_string(i, interpolated):
        # i points at the opening quote
        i += 1
        while i < n:
            c = src[i]
            if c == "\\":
                i += 2; continue
            if c == '"':
                return i + 1
            if interpolated and c == "{":
                if src[i + 1:i + 2] == "{":
                    i += 2; continue
                depth = 1; i += 1
                while i < n and depth:
                    if src[i] == '"':
                        i = skip_regular_string(i, False); continue
                    if src[i] == "{": depth += 1
                    elif src[i] == "}": depth -= 1
                    i += 1
                continue
            i += 1
        return i
    while i < n:
        c = src[i]
        nxt = src[i + 1:i + 2]
        if c == "/" and nxt == "/":
            while i < n and src[i] != "\n": i += 1
        elif c == "/" and nxt == "*":
            j = src.find("*/", i + 2); j = n if j < 0 else j + 2
            out.append("\n" * src[i:j].count("\n")); i = j
        elif c == "@" and nxt == '"':
            i += 2
            while i < n:
                if src[i] == '"':
                    if src[i + 1:i + 2] == '"': i += 2; continue
                    i += 1; break
                i += 1
            out.append('""')
        elif c == "$" and nxt == '"':
            j = skip_regular_string(i + 1, True)
            out.append('""' + "\n" * src[i:j].count("\n")); i = j
        elif c == '"':
            j = skip_regular_string(i, False)
            out.append('""' + "\n" * src[i:j].count("\n")); i = j
        elif c == "'":
            j = i + 1
            while j < n and src[j] != "'":
                j += 2 if src[j] == "\\" else 1
            out.append("''"); i = j + 1
        else:
            out.append(c); i += 1
    return "".join(out)

stripped = {p: strip_code(p.read_text(encoding="utf-8")) for p in cs_files}

# ---------------------------------------------------------------- 1. brackets
bad = []
for p, code in stripped.items():
    for o, c in ("{}", "()", "[]"):
        if code.count(o) != code.count(c):
            bad.append("%s: %s%s %d/%d" % (p.relative_to(ROOT), o, c, code.count(o), code.count(c)))
report(not bad, "balanced {} () [] in %d C# files" % len(cs_files), "\n".join(bad))

# ---------------------------------------------------------------- 2. declarations & usings
decl_re = re.compile(r"\b(?:class|struct|interface|enum|record)\s+(?:struct\s+|class\s+)?([A-Z]\w*)")
types = collections.defaultdict(list)
namespaces = set()
for p, code in stripped.items():
    for m in decl_re.finditer(code):
        types[m.group(1)].append(p)
    for m in re.finditer(r"^\s*namespace\s+([\w.]+)", code, re.M):
        namespaces.add(m.group(1))
bad = []
for p, code in stripped.items():
    for m in re.finditer(r"^\s*using\s+(?:static\s+)?(AccountingERP[\w.]*)\s*;", code, re.M):
        if m.group(1) not in namespaces:
            bad.append("%s: using %s" % (p.relative_to(ROOT), m.group(1)))
report(not bad, "every 'using AccountingERP.*' names a declared namespace (%d namespaces)" % len(namespaces), "\n".join(bad))

# ---------------------------------------------------------------- 3. Type.Member references
ident_re = re.compile(r"\b[A-Za-z_]\w*\b")
idents = {T: set().union(*[set(ident_re.findall(stripped[f])) for f in files]) for T, files in types.items()}
usage_re = re.compile(r"(?<![\w.])([A-Z]\w*)\.([A-Za-z_]\w*)")
bad = []
checked = 0
for p, code in stripped.items():
    for m in usage_re.finditer(code):
        T, member = m.group(1), m.group(2)
        if T in idents:
            checked += 1
            if member not in idents[T]:
                bad.append("%s: %s.%s" % (p.relative_to(ROOT), T, member))
report(not bad, "%d 'Type.Member' references resolve to members declared in the type's file" % checked, "\n".join(sorted(set(bad))))

# ---------------------------------------------------------------- 4. error codes
codes_src = (ROOT / "src/AccountingERP.Domain/Common/ErrorCodes.cs").read_text(encoding="utf-8")
declared = set(re.findall(r"public const string (\w+) =", codes_src))
used = set()
for p, code in stripped.items():
    used |= set(re.findall(r"\bErrorCodes\.(\w+)", code))
missing = used - declared
report(not missing, "all %d ErrorCodes.* usages exist (%d codes declared)" % (len(used), len(declared)), ", ".join(sorted(missing)))
msgs_src = (ROOT / "src/AccountingERP.Application/Localization/FaMessages.cs").read_text(encoding="utf-8")
templated = set(re.findall(r"\[ErrorCodes\.(\w+)\]\s*=", msgs_src))
report(declared == templated, "every error code has exactly one Persian message", "no message: %s\nunknown: %s" % (sorted(declared - templated), sorted(templated - declared)))
unused = declared - used
report(not unused, "every declared error code is raised somewhere or translated", ", ".join(sorted(unused)))

# placeholders used in messages must be supplied by the code that raises that error
placeholder_args = {}
for m in re.finditer(r"\[ErrorCodes\.(\w+)\]\s*=\s*\"((?:[^\"\\]|\\.)*)\"", msgs_src):
    placeholder_args[m.group(1)] = set(re.findall(r"\{(\w+)\}", m.group(2)))
bad = []
for p, code in stripped.items():
    pass
raw_all = {p: p.read_text(encoding="utf-8") for p in cs_files if "/src/" in p.as_posix()}
for code_name, needed in placeholder_args.items():
    if not needed:
        continue
    supplied_any = False
    for p, raw in raw_all.items():
        for m in re.finditer(r"new DomainException\(\s*ErrorCodes\.%s\b(.*?)\);" % code_name, raw, re.S):
            supplied_any = True
            args = set(re.findall(r'\("(\w+)"\s*,', m.group(1)))
            if not needed <= args:
                bad.append("%s in %s: needs %s, passes %s" % (code_name, p.name, sorted(needed), sorted(args)))
    if not supplied_any:
        bad.append("%s has placeholders %s but is never raised with new DomainException(...)" % (code_name, sorted(needed)))
report(not bad, "every placeholder in a Persian message is supplied where the error is raised", "\n".join(bad))

# ---------------------------------------------------------------- 5. text hygiene
all_text = [p for p in ROOT.rglob("*") if p.is_file() and p.suffix in {".cs", ".xaml", ".md", ".yml", ".csproj", ".props", ".sql", ".ps1", ".json", ".manifest", ".isl", ".iss"}
            and "/obj/" not in p.as_posix() and "/bin/" not in p.as_posix()]
arabic = {"\u064A": "ARABIC YEH", "\u0643": "ARABIC KAF", "\u0649": "ALEF MAKSURA", "\u0640": "TATWEEL"}
bad = []
for p in all_text:
    t = p.read_text(encoding="utf-8")
    for ch, name in arabic.items():
        if ch in t:
            bad.append("%s contains %s" % (p.relative_to(ROOT), name))
report(not bad, "no Arabic letter variants in %d text files (Persian text uses U+06CC / U+06A9)" % len(all_text), "\n".join(bad))

bad = []
for p in all_text:
    if "/src/" in p.as_posix() or "/tests/" in p.as_posix():
        t = p.read_text(encoding="utf-8")
        for word in ("TODO", "FIXME", "NotImplementedException", "Coming Soon", "HACK"):
            if word in t:
                bad.append("%s contains %s" % (p.relative_to(ROOT), word))
report(not bad, "no TODO / FIXME / NotImplementedException / Coming Soon in src and tests", "\n".join(bad))

bad = []
for p in cs_files:
    for no, line in enumerate(p.read_text(encoding="utf-8").splitlines(), 1):
        if re.search(r"\b(double|float)\b", strip_code(line)) and "/src/" in p.as_posix():
            bad.append("%s:%d %s" % (p.relative_to(ROOT), no, line.strip()))
report(not bad, "no floating point types in production code (money is decimal)", "\n".join(bad))

# ---------------------------------------------------------------- 6. xml / project structure
bad = []
for p in ROOT.rglob("*"):
    if p.suffix in {".csproj", ".props", ".xaml", ".manifest"} and "/obj/" not in p.as_posix():
        try:
            ET.parse(p)
        except ET.ParseError as e:
            bad.append("%s: %s" % (p.relative_to(ROOT), e))
report(not bad, "csproj / props / xaml / manifest files are well-formed XML", "\n".join(bad))

bad = []
for p in ROOT.rglob("*.csproj"):
    for m in re.finditer(r'<ProjectReference Include="([^"]+)"', p.read_text(encoding="utf-8")):
        if not (p.parent / m.group(1).replace("\\", "/")).resolve().exists():
            bad.append("%s -> %s" % (p.relative_to(ROOT), m.group(1)))
    for m in re.finditer(r'<EmbeddedResource Include="([^"*]+)"', p.read_text(encoding="utf-8")):
        if not (p.parent / m.group(1).replace("\\", "/")).resolve().exists():
            bad.append("%s -> %s" % (p.relative_to(ROOT), m.group(1)))
sln = (ROOT / "AccountingERP.sln").read_text(encoding="utf-8")
for m in re.finditer(r'"([^"]+\.csproj)"', sln):
    if not (ROOT / m.group(1).replace("\\", "/")).exists():
        bad.append("sln -> " + m.group(1))
report(not bad, "ProjectReference / EmbeddedResource / .sln paths exist", "\n".join(bad))

central = set(re.findall(r'<PackageVersion Include="([^"]+)"', (ROOT / "Directory.Packages.props").read_text(encoding="utf-8")))
referenced = set()
for p in ROOT.rglob("*.csproj"):
    referenced |= set(re.findall(r'<PackageReference Include="([^"]+)"', p.read_text(encoding="utf-8")))
    if re.search(r'<PackageReference[^>]*Version=', p.read_text(encoding="utf-8")):
        failures.append("inline package version in " + p.name)
report(referenced <= central, "every PackageReference has a central version (%d packages)" % len(referenced), str(sorted(referenced - central)))

# ---------------------------------------------------------------- 7. XAML (every file under the WPF project)
wpf_dir = ROOT / "src" / "AccountingERP.Presentation.Wpf"
xaml_files = sorted(p for p in wpf_dir.rglob("*.xaml") if "/obj/" not in p.as_posix())
app_xaml_text = (wpf_dir / "App.xaml").read_text(encoding="utf-8")
app_keys = set(re.findall(r'x:Key="(\w+)"', app_xaml_text))
vm_sources = [p for p in cs_files if p.is_relative_to(wpf_dir) and ("/ViewModels/" in p.as_posix() or "/Mvvm/" in p.as_posix() or p.name == "MainViewModel.cs")]
vm_idents = set()
for p in vm_sources:
    vm_idents |= set(re.findall(r"\b[A-Za-z_]\w*\b", stripped[p]))
view_classes = set()
problems = []
for xaml in xaml_files:
    text = xaml.read_text(encoding="utf-8")
    rel = xaml.relative_to(ROOT).as_posix()
    cls = re.search(r'x:Class="([\w.]+)"', text)
    if cls:
        short = cls.group(1).split(".")[-1]
        view_classes.add(short)
        code_path = xaml.parent / (xaml.name + ".cs")
        if not code_path.exists():
            problems.append("%s: missing code-behind %s" % (rel, code_path.name))
        else:
            code = code_path.read_text(encoding="utf-8")
            if not re.search(r"partial class %s\b" % short, code):
                problems.append("%s: code-behind has no 'partial class %s'" % (rel, short))
            for handler in re.findall(r'(?:Click|Checked|Unchecked|SelectionChanged|Loaded)="(\w+)"', text):
                if not re.search(r"void %s\(" % handler, code):
                    problems.append("%s: handler %s is missing in code-behind" % (rel, handler))
    local_keys = set(re.findall(r'x:Key="(\w+)"', text))
    for key in re.findall(r"(?:StaticResource|DynamicResource)\s+(\w+)", text):
        if key not in app_keys and key not in local_keys:
            problems.append("%s: resource %s is not defined" % (rel, key))
    for path, rest in re.findall(r"\{Binding\s+(?:Path=)?([A-Za-z_][\w.]*)([^}]*)", text):
        if ("RelativeSource" in rest or "ElementName" in rest) and not path.startswith("DataContext."):
            continue
        root_name = path[len("DataContext."):].split(".")[0] if path.startswith("DataContext.") else path.split(".")[0]
        if root_name != "DataContext" and root_name not in vm_idents:
            problems.append("%s: binding path '%s' matches no view model member" % (rel, path))
used_views = set()
for xaml in xaml_files:
    used_views |= set(re.findall(r"<views:(\w+)", xaml.read_text(encoding="utf-8")))
for name in sorted(used_views - view_classes):
    problems.append("views:%s is used but no XAML declares it" % name)
for name in re.findall(r"\{x:Type vm:(\w+)\}", app_xaml_text):
    if not re.search(r"\bclass %s\b" % name, "\n".join(stripped[p] for p in vm_sources)):
        problems.append("App.xaml: view model %s does not exist" % name)
dialog_vms = sorted(set(re.findall(r"class (\w+) : DialogViewModelBase", "\n".join(stripped[p] for p in vm_sources))))
dialog_service = (wpf_dir / "Services" / "DialogService.cs").read_text(encoding="utf-8")
for name in dialog_vms:
    if not re.search(r"\b%s\s*=>" % name, dialog_service):
        problems.append("DialogService has no window for %s" % name)
report(not problems, "XAML: code-behind, handlers, resources, bindings, view models and dialog windows all line up (%d XAML files)" % len(xaml_files), "\n".join(problems))
report("StartupUri" not in app_xaml_text, "App.xaml has no StartupUri (startup is code-driven)")

# ---------------------------------------------------------------- 7b. WPF implicit usings
# The WPF SDK does NOT add System.IO, System.Threading or System.Net.Http as implicit usings
# (they clash with WPF types such as System.Windows.Shapes.Path). The first CI build failed on exactly this.
wpf_needs = {
    "System.IO": ("Path", "File", "Directory", "FileInfo", "DirectoryInfo", "StreamReader", "StreamWriter", "FileStream", "MemoryStream"),
    "System.Threading": ("CancellationToken", "CancellationTokenSource", "SemaphoreSlim", "Interlocked", "Thread"),
    "System.Net.Http": ("HttpClient",),
}
bad = []
wpf_files = [p for p in cs_files if "/src/AccountingERP.Presentation.Wpf/" in p.as_posix()]
for p in wpf_files:
    raw = p.read_text(encoding="utf-8")
    code = stripped[p]
    for namespace, names in wpf_needs.items():
        has_using = re.search(r"^\s*using\s+%s\s*;" % re.escape(namespace), raw, re.M) is not None
        for name in names:
            if re.search(r"(?<![\w.])%s\b" % name, code) and not has_using:
                bad.append("%s uses %s but has no 'using %s;'" % (p.relative_to(ROOT), name, namespace))
report(not bad, "WPF files import System.IO / System.Threading / System.Net.Http explicitly where they use them (%d files)" % len(wpf_files), "\n".join(sorted(set(bad))))

# ---------------------------------------------------------------- 7c. missing using directives
# Three CI builds in a row stopped on a missing 'using' (System.IO, then RenderMode, then JournalLineDraft in a test).
# For every file: a type declared in this repository, or one of the well-known framework types below, that is used by its simple
# name although its namespace is not in scope there (same or enclosing namespace, a using, a global using, a project <Using>).
FRAMEWORK_TYPES = {
    "System.Windows.Interop": ("RenderMode",),
    "System.Windows.Media": ("RenderOptions",),
    "System.Windows.Threading": ("DispatcherPriority",),
    "System.Diagnostics": ("Stopwatch",),
    "System.Globalization": ("CultureInfo", "NumberStyles", "DateTimeStyles"),
    "System.Text": ("StringBuilder", "UTF8Encoding"),
    "System.Text.RegularExpressions": ("Regex",),
    "System.Collections.ObjectModel": ("ObservableCollection",),
    "System.ComponentModel": ("INotifyPropertyChanged", "PropertyChangedEventArgs"),
    "System.Runtime.CompilerServices": ("CallerMemberName",),
}
decl_re = re.compile(r"\b(?:class|record|struct|interface|enum)\s+([A-Z]\w*)")
ns_re = re.compile(r"^\s*namespace\s+([\w.]+)\s*[;{]", re.M)
using_re = re.compile(r"^\s*(?:global\s+)?using\s+(?!static\b)(?![\w.]+\s*=)([\w.]+)\s*;", re.M)
global_using_re = re.compile(r"^\s*global\s+using\s+(?!static\b)([\w.]+)\s*;", re.M)
use_re = re.compile(r"(?<![\w.@])([A-Z]\w*)\b(?!\s*(?:=(?![=>])|:(?!:)))")

def project_dir(p):
    for parent in p.parents:
        if any(parent.glob("*.csproj")):
            return parent
    return ROOT

declared = collections.defaultdict(set)
file_ns = {}
for p in cs_files:
    m = ns_re.search(stripped[p])
    file_ns[p] = m.group(1) if m else ""
    for name in decl_re.findall(stripped[p]):
        declared[name].add(file_ns[p])
project_usings = collections.defaultdict(set)
for p in cs_files:
    pd = project_dir(p)
    for csproj in pd.glob("*.csproj"):
        project_usings[pd] |= set(re.findall(r'<Using\s+Include="([\w.]+)"', csproj.read_text(encoding="utf-8")))
    project_usings[pd] |= set(global_using_re.findall(p.read_text(encoding="utf-8")))
missing = []
for p in cs_files:
    raw = p.read_text(encoding="utf-8")
    ns = file_ns[p]
    visible = set(using_re.findall(raw)) | project_usings[project_dir(p)]
    code = re.sub(r"^\s*(?:global\s+)?(?:using|namespace)\b[^\n]*", "", stripped[p], flags=re.M)
    own = set(decl_re.findall(code))
    members = set(re.findall(r"[\w>\]?]\s+([A-Z]\w*)\s*(?:\{|=|;|,|\)|=>)", code))
    seen = set()
    for name in use_re.findall(code):
        if name in seen or name in own or name in members:
            continue
        seen.add(name)
        if name in declared and not any(n == ns or ns.startswith(n + ".") or n in visible for n in declared[name]):
            missing.append("%s uses %s without 'using %s;'" % (p.relative_to(ROOT), name, sorted(declared[name])[0]))
        for namespace, names in FRAMEWORK_TYPES.items():
            if name in names and namespace not in visible:
                missing.append("%s uses %s without 'using %s;'" % (p.relative_to(ROOT), name, namespace))
report(not missing, "every type used by its simple name has its namespace in scope (%d C# files)" % len(cs_files), "\n".join(sorted(set(missing))))

# ---------------------------------------------------------------- 7d. installer scripts
# The installer cannot be compiled here (ISCC needs Windows), so its typical slips are checked instead.
iss_path, isl_path = ROOT / "installer" / "AccountingERP.iss", ROOT / "installer" / "Persian.isl"
if iss_path.exists() or isl_path.exists():
    problems = []
    if not (iss_path.exists() and isl_path.exists()):
        problems.append("installer/AccountingERP.iss and installer/Persian.isl must both exist")
    else:
        iss_bytes, isl_bytes = iss_path.read_bytes(), isl_path.read_bytes()
        iss, isl = iss_bytes.decode("utf-8"), isl_bytes.decode("utf-8")
        if any(b > 127 for b in iss_bytes):
            problems.append("AccountingERP.iss must be ASCII only (a script without a BOM is read as ANSI); Persian text belongs in Persian.isl")
        if isl_bytes.startswith(b"\xef\xbb\xbf"):
            problems.append("Persian.isl must be UTF-8 without a BOM")
        if not re.search(r"^AppId=\{\{[0-9A-Fa-f]{8}(?:-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}\}\s*$", iss, re.M):
            problems.append("AppId must be a fixed GUID written as {{GUID} (one closing brace)")
        for needed in ("RightToLeft=yes", "LanguageID=$0429", "LanguageCodePage=0"):
            if needed not in isl:
                problems.append("Persian.isl [LangOptions] lacks " + needed)
        headers = re.findall(r"^\[(\w+)\]\s*$", isl, re.M)
        bodies = re.split(r"^\[\w+\]\s*$", isl, flags=re.M)[1:]
        sections = dict(zip(headers, bodies))
        defined = set(re.findall(r"^(\w+)=", sections.get("CustomMessages", ""), re.M))
        used = set(re.findall(r"\{cm:(\w+)", iss)) | set(re.findall(r"CustomMessage\('(\w+)'\)", iss))
        problems += ["custom message '%s' is used by the script but not defined in Persian.isl" % m for m in sorted(used - defined)]
        setup_body = dict(zip(re.findall(r"^\[(\w+)\]\s*$", iss, re.M), re.split(r"^\[\w+\]\s*$", iss, flags=re.M)[1:])).get("Setup", "")
        problems += ["[Setup] line with a trailing comment (Inno would read it as part of the value): " + l.strip()
                     for l in re.findall(r"^\w+=[^\n]*[ \t];[^\n]*$", setup_body, re.M)]
        for needed in ("..\\publish\\win-x64", "Is64BitInstallMode", "OutputBaseFilename=AccountingERP-Setup-"):
            if needed not in iss:
                problems.append("AccountingERP.iss lacks " + needed)
        if "MessagesFile: \"compiler:Default.isl,Persian.isl\"" not in iss:
            problems.append("[Languages] must read Default.isl first and Persian.isl after it, so untranslated messages fall back to English")
    report(not problems, "installer scripts: ASCII .iss, UTF-8 Persian.isl, RTL, fixed AppId, every {cm:...} defined", "\n".join(problems))

# ---------------------------------------------------------------- 7e. built-in help
help_dir = ROOT / "src" / "AccountingERP.Presentation.Wpf" / "Help"
if help_dir.exists():
    problems = []
    topics = {}
    for p in sorted(help_dir.glob("*.txt")):
        raw = p.read_bytes()
        if raw.startswith(b"\xef\xbb\xbf"):
            problems.append("%s: help files must be UTF-8 without a BOM" % p.name)
        text = raw.decode("utf-8")
        head, sep, body = text.partition("\n---\n")
        if not sep:
            problems.append("%s: no '---' line after the header" % p.name)
            continue
        fields = dict(line.split(":", 1) for line in head.splitlines() if ":" in line)
        for needed in ("title", "group", "order"):
            if needed not in fields or not fields[needed].strip():
                problems.append("%s: header lacks %s" % (p.name, needed))
        if "order" in fields and not fields["order"].strip().isdigit():
            problems.append("%s: order must be a number" % p.name)
        if len(body.split()) < 25:
            problems.append("%s: the topic is almost empty" % p.name)
        if re.search(r"[\u064a\u0643]", text):
            problems.append("%s: Arabic yeh/kaf instead of the Persian letters" % p.name)
        topics[p.stem] = fields
    wpf_text = "\n".join(p.read_text(encoding="utf-8") for p in (ROOT / "src").rglob("*.cs") if "Presentation" in p.as_posix())
    used = set(re.findall(r'HelpKey\s*=>\s*"([\w.]+)"', wpf_text)) | set(re.findall(r'OpenHelp\("([\w.]+)"\)', wpf_text)) | set(re.findall(r'_help\("([\w.]+)"\)', wpf_text))
    used |= {k[5:] for k in re.findall(r'"(help\.[\w]+)"', wpf_text)}
    used |= set(re.findall(r'new\([^;]*?,\s*"(\w+)"\s*\);\s*$', wpf_text, re.M)) & set(topics)
    for key in sorted(used):
        if key not in topics:
            problems.append("a screen points to help topic '%s' but no Help/%s.txt exists" % (key, key))
    report(not problems and len(topics) >= 20, "built-in help: %d topics, all with title/group/order, UTF-8, every referenced topic exists" % len(topics), "\n".join(problems))

# ---------------------------------------------------------------- 8. tests
facts = theories = 0
arity_bad = []
for p in cs_files:
    if "/tests/" not in p.as_posix():
        continue
    code = stripped[p]
    raw = p.read_text(encoding="utf-8")
    facts += len(re.findall(r"\[Fact\]", code))
    theories += len(re.findall(r"\[Theory\]", code))
    for m in re.finditer(r"\[Theory\]((?:\s*\[InlineData\((?:.|\n)*?\)\]\s*)+)\s*public\s+(?:async\s+Task|void)\s+(\w+)\(([^)]*)\)", raw):
        params = [x for x in m.group(3).split(",") if x.strip()]
        for d in re.finditer(r"\[InlineData\(((?:.|\n)*?)\)\]", m.group(1)):
            depth, count, instr, esc = 0, 1, False, False
            body = d.group(1)
            for ch in body:
                if instr:
                    if esc: esc = False
                    elif ch == "\\": esc = True
                    elif ch == '"': instr = False
                    continue
                if ch == '"': instr = True
                elif ch in "([{": depth += 1
                elif ch in ")]}": depth -= 1
                elif ch == "," and depth == 0: count += 1
            if count != len(params):
                arity_bad.append("%s.%s: InlineData has %d values, method has %d parameters" % (p.name, m.group(2), count, len(params)))
report(not arity_bad, "InlineData arity matches the method parameters in every [Theory]", "\n".join(arity_bad))
no_data = []
for p in cs_files:
    if "/tests/" in p.as_posix():
        for m in re.finditer(r"\[Theory\]\s*(?!\s*\[InlineData)", p.read_text(encoding="utf-8")):
            no_data.append(p.name)
report(not no_data, "every [Theory] has InlineData", str(no_data))
asserts = collections.Counter()
for p in cs_files:
    if "/tests/" in p.as_posix():
        asserts.update(re.findall(r"\bAssert\.(\w+)", stripped[p]))
print("INFO  tests: %d [Fact] + %d [Theory]; Assert APIs used: %s" % (facts, theories, ", ".join("%s(%d)" % kv for kv in sorted(asserts.items()))))

print()
print("FAILED CHECKS: %d -> %s" % (len(failures), failures) if failures else "ALL STATIC CHECKS PASSED")
sys.exit(1 if failures else 0)
