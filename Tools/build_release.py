"""Build the allowlisted VPM release package for dev.mii.variant-mixin."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import zipfile

REPO_ROOT = Path(__file__).resolve().parents[1]
PACKAGE = REPO_ROOT / "Packages" / "dev.mii.variant-mixin"
PACKAGE_ID = "dev.mii.variant-mixin"
REPOSITORY = "mii443/VariantMixin"

PACKAGE_FILES = [
    "package.json",
    "Runtime/dev.mii.variant-mixin.runtime.asmdef",
    "Runtime/VariantMixinComponent.cs",
    "Editor/dev.mii.variant-mixin.editor.asmdef",
    "Editor/AssemblyInfo.cs",
    "Editor/VariantMixinPlugin.cs",
    "Editor/VariantMixinPass.cs",
    "Editor/Models/HierarchyLocator.cs",
    "Editor/Models/MixinPlan.cs",
    "Editor/Pipeline/SourceValidator.cs",
    "Editor/Pipeline/DiffAnalyzer.cs",
    "Editor/Pipeline/PlanValidator.cs",
    "Editor/Pipeline/PropertyDiffUtility.cs",
    "Editor/Pipeline/DiffApplier.cs",
    "Editor/Pipeline/ReferenceRemapper.cs",
    "Editor/Pipeline/Sanitizer.cs",
    "Editor/Pipeline/ResultValidator.cs",
    "Editor/Pipeline/ExclusionRules.cs",
    "Editor/Inspector/VariantMixinEditor.cs",
    "Editor/Inspector/VariantMixinMenu.cs",
]

PACKAGE_DIR_METAS = [
    "Runtime.meta",
    "Editor.meta",
    "Editor/Models.meta",
    "Editor/Pipeline.meta",
    "Editor/Inspector.meta",
]

ROOT_DOC_FILES = {
    "README.md": REPO_ROOT / "README.md",
    "LICENSE.md": REPO_ROOT / "LICENSE",
    "CHANGELOG.md": REPO_ROOT / "CHANGELOG.md",
}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=REPO_ROOT / "dist")
    parser.add_argument("--tag", default="", help="If supplied, must equal v<package version>.")
    args = parser.parse_args()

    package_paths = PACKAGE_FILES + [name + ".meta" for name in PACKAGE_FILES] + PACKAGE_DIR_METAS
    entries: dict[str, Path] = {}

    for rel in package_paths:
        source = PACKAGE / rel
        if not source.is_file() or source.is_symlink() or PACKAGE not in source.resolve().parents:
            raise RuntimeError(f"Missing or unsafe release file: {source}")
        entries[rel] = source

    for zip_name, source in ROOT_DOC_FILES.items():
        if not source.is_file() or source.is_symlink() or REPO_ROOT not in source.resolve().parents:
            raise RuntimeError(f"Missing or unsafe root doc file: {source}")
        entries[zip_name] = source

    manifest = json.loads((PACKAGE / "package.json").read_text(encoding="utf-8"))
    name, version = manifest["name"], manifest["version"]
    if name != PACKAGE_ID or not re.fullmatch(r"[0-9A-Za-z.+-]+", version):
        raise RuntimeError("Invalid package identity or version.")
    tag = "v" + version
    filename = f"{name}-{version}.zip"
    expected_url = f"https://github.com/{REPOSITORY}/releases/download/{tag}/{filename}"
    if manifest.get("url") != expected_url or (args.tag and args.tag != tag):
        raise RuntimeError(
            f"The package version ({version}), release URL ({manifest.get('url')}), "
            f"and Git tag ({args.tag}) must agree with {expected_url}."
        )
    if not manifest.get("author", {}).get("name") or not manifest["author"].get("email"):
        raise RuntimeError("Public author name and contact email are required.")

    args.output.mkdir(parents=True, exist_ok=True)
    archive = args.output / filename
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as bundle:
        for zip_name in sorted(entries):
            info = zipfile.ZipInfo(zip_name, (1980, 1, 1, 0, 0, 0))
            info.create_system = 3
            info.external_attr = 0o100644 << 16
            info.compress_type = zipfile.ZIP_DEFLATED
            bundle.writestr(info, entries[zip_name].read_bytes().replace(b"\r\n", b"\n"))

    digest = hashlib.sha256(archive.read_bytes()).hexdigest()
    archive.with_suffix(".zip.sha256").write_text(f"{digest}  {filename}\n", encoding="ascii", newline="\n")
    archive.with_suffix(".files.txt").write_text("\n".join(sorted(entries)) + "\n", encoding="utf-8", newline="\n")
    (args.output / "package.json").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
        newline="\n",
    )
    print(f"Created {archive} ({archive.stat().st_size} bytes, {len(entries)} files)")
    print(f"SHA256 {digest}")


if __name__ == "__main__":
    main()
