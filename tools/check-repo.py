#!/usr/bin/env python3
"""Cheap repository checks that need no game files (the game's DLLs are not available in CI).

  1. Every Data/*.sbc definition file is well-formed XML (a broken definition stops the mod from loading).
  2. CargoTeleporter.csproj lists exactly the .cs files in Data/Scripts/CargoTeleporter (the project is only for
     the IDE, but a stale list silently hides new files from it).
  3. The newest version in the README changelog matches <ModVersion> in metadata.mod.
  4. steam-description.txt (the Steam BBCode copy of the README) fits Steam's 8000 character limit, has balanced
     tags, no leftover Markdown, and the same newest version.

Usage: python3 tools/check-repo.py   (exit code 1 when a check fails)
"""
import glob
import os
import re
import sys
import xml.dom.minidom

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
errors = []


def path(*parts):
    return os.path.join(ROOT, *parts)


def read(*parts):
    with open(path(*parts), encoding="utf-8-sig") as handle:
        return handle.read()


# 1. definitions are well-formed XML
for sbc in sorted(glob.glob(path("Data", "*.sbc"))):
    try:
        xml.dom.minidom.parse(sbc)
    except Exception as ex:  # xml.parsers.expat.ExpatError and friends
        errors.append("%s is not well-formed XML: %s" % (os.path.relpath(sbc, ROOT), ex))

# 2. the csproj lists exactly the scripts on disk
scripts_dir = path("Data", "Scripts", "CargoTeleporter")
on_disk = {name for name in os.listdir(scripts_dir) if name.endswith(".cs")}
listed = set(re.findall(r'<Compile Include="([^"]+\.cs)"', read("Data", "Scripts", "CargoTeleporter", "CargoTeleporter.csproj")))
for name in sorted(on_disk - listed):
    errors.append("CargoTeleporter.csproj does not list %s" % name)
for name in sorted(listed - on_disk):
    errors.append("CargoTeleporter.csproj lists %s, which does not exist" % name)

# 3. changelog version == mod version
mod_version = re.search(r"<ModVersion>([^<]+)</ModVersion>", read("metadata.mod"))
changelog = re.search(r"^\*\*(\d+(?:\.\d+)+) \(\d{4}-\d{2}-\d{2}\)\*\*", read("README.md"), re.M)
if not mod_version:
    errors.append("metadata.mod has no <ModVersion>")
elif not changelog:
    errors.append("README.md has no changelog entry like '**2.1 (2026-12-07)**'")
elif mod_version.group(1).strip() != changelog.group(1):
    errors.append("metadata.mod is version %s but the newest changelog entry is %s" % (mod_version.group(1).strip(), changelog.group(1)))

# 4. the Steam description
STEAM_LIMIT = 8000  # k_cchPublishedDocumentDescriptionMax
steam = read("steam-description.txt")
if len(steam) > STEAM_LIMIT:
    errors.append("steam-description.txt is %d characters; Steam allows %d" % (len(steam), STEAM_LIMIT))
for tag in ("h1", "h2", "h3", "b", "i", "u", "list", "code", "quote", "url"):
    opened = len(re.findall(r"\[%s(?:=[^\]]*)?\]" % tag, steam))
    closed = len(re.findall(r"\[/%s\]" % tag, steam))
    if opened != closed:
        errors.append("steam-description.txt has %d [%s] but %d [/%s]" % (opened, tag, closed, tag))
for markdown, what in (("```", "a Markdown code fence"), ("**", "Markdown bold"), ("\n## ", "a Markdown heading"), ("\n# ", "a Markdown heading")):
    if markdown in "\n" + steam:
        errors.append("steam-description.txt contains %s; Steam needs BBCode" % what)
steam_version = re.search(r"\[b\](\d+(?:\.\d+)+) \(\d{4}-\d{2}-\d{2}\)\[/b\]", steam)
if not steam_version:
    errors.append("steam-description.txt has no changelog entry like '[b]2.1 (2026-12-07)[/b]'")
elif mod_version and mod_version.group(1).strip() != steam_version.group(1):
    errors.append("metadata.mod is version %s but the newest Steam changelog entry is %s" % (mod_version.group(1).strip(), steam_version.group(1)))

if errors:
    print("Repository checks failed:")
    for error in errors:
        print("  - " + error)
    sys.exit(1)

print("Repository checks passed (%d definition files, %d scripts, version %s, Steam description %d/%d characters)." %
      (len(glob.glob(path("Data", "*.sbc"))), len(on_disk), mod_version.group(1).strip(), len(steam), STEAM_LIMIT))
