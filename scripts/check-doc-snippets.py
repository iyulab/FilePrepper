#!/usr/bin/env python3
"""Compiles the C# snippets of the README and of docs/ against the library, so that an example a reader copies builds.

    python3 scripts/check-doc-snippets.py [--keep]

Every ```csharp block is a method of its own with the `using` lines it states, or, when it states none, those of the block above it. A
block that cannot stand in a method (a listing of signatures, code for a host this library does not reference) is marked
`<!-- not compiled: reason -->` on the line above it and is left out.
Links between the documents are followed too. Line numbers in the errors are those of the document. Needs the .NET SDK and nothing else.
"""
import os, re, shutil, subprocess, sys, tempfile
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
DOCS = ["README.md"] + sorted("docs/" + f for f in os.listdir(os.path.join(ROOT, "docs")) if f.endswith(".md"))
PROJECT = """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Library</OutputType><TargetFramework>net10.0</TargetFramework>
<ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><NoWarn>CS1998;CS0219;CS8602;CS8604;CS8321</NoWarn></PropertyGroup>
<ItemGroup><ProjectReference Include="{0}" /></ItemGroup></Project>"""
USING = re.compile(r"^using [\w.]+;[ \t]*$", re.M)

def snippets(text):
    """(line of the first code line, code, left out) of every C# block."""
    for m in re.finditer(r"^```csharp\n(.*?)^```", text, re.S | re.M):
        yield text.count("\n", 0, m.start()) + 2, m.group(1), text[:m.start()].rstrip().rsplit("\n", 1)[-1].startswith("<!-- not compiled: ")

def dead_links(doc, text):
    for m in re.finditer(r"\]\((?!https?:|mailto:|#)([^)#\s]+)", text):
        if not os.path.exists(os.path.join(ROOT, os.path.dirname(doc), m.group(1))):
            yield f"{doc}({text.count(chr(10), 0, m.start()) + 1}): error: no file {m.group(1)}"

def main():
    work = tempfile.mkdtemp(prefix="doc-snippets-"); compiled = skipped = 0; dead = []
    with open(os.path.join(work, "Snippets.csproj"), "w") as f: f.write(PROJECT.format(os.path.join(ROOT, "src", "FilePrepper", "FilePrepper.csproj")))
    for doc in DOCS:
        with open(os.path.join(ROOT, doc), encoding="utf-8") as f: text = f.read()
        usings = []; dead += dead_links(doc, text)
        for line, code, left_out in snippets(text):
            if left_out: skipped += 1; continue
            usings = [u.strip() for u in USING.findall(code)] or usings
            body = USING.sub("", code)   # leaves the empty lines, so the numbering holds
            with open(os.path.join(work, f"S{compiled}.cs"), "w", encoding="utf-8") as f:
                f.write("\n".join(usings) + f"\nnamespace Snippet{compiled};\nclass S\n{{\n    static async Task Run()\n    {{\n#line {line} \"{doc}\"\n{body}\n    }}\n}}\n")
            compiled += 1
    if compiled < 20: sys.exit(f"only {compiled} snippets found - the reader of the documents is broken")
    done = subprocess.run(["dotnet", "build", work, "--nologo", "-v", "q"], capture_output=True, text=True, cwd=work)
    where = re.compile(r"^.*?(?=(?:docs/)?[\w-]+\.md\()|\s*\[[^\]]*\]$")
    errors = sorted({where.sub("", l.strip()) for l in done.stdout.splitlines() if ": error " in l})
    if "--keep" in sys.argv: print(work)
    else: shutil.rmtree(work)
    print("\n".join(errors) if errors or done.returncode == 0 else done.stdout + done.stderr)
    print(*dead, sep="\n", end="\n" if dead else "")
    print(f"{compiled} snippets compiled, {skipped} left out, {len(errors)} errors, {len(dead)} dead links")
    sys.exit(1 if done.returncode or dead else 0)

main()
