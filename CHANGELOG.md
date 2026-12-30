# Changelog

## 0.2.0 - 2026-12-30

### Added
- Nested Mixin support with depth-first recursive execution, `(priority, hierarchy order)` stable sorting, Added Subtree & Added Component nested marker collection, ancestor GUID stack cycle detection, and max recursion depth limit (8).
- Three-way Property Modifications (`PropertyDiffUtility`) comparing Base / Source / Target for existing Components and non-root GameObjects (`m_IsActive`, `m_Layer`, `m_TagString`), with Base-locator normalized `ObjectReference` equality, whole-array three-way comparison, `ConflictPolicy` (`KeepTarget` / `PreferSource` / `Error`), exclusion rules, reference remapping, and pre-change rollback restoration.
- Enabled v0.2 Property Modifications options and non-dirty Nested Mixin / Property Modification preview in `VariantMixinEditor`.
- Expanded EditMode automated test suite to 57 passing test cases (including #10b, #7, #18, and extended #24).

## 0.1.1 - 2026-12-30

### Fixed
- Apply Variant Mixins in NDMF `FirstChance` before VRCLens MA Installer so it can process added rigs. Ignore Mixins under `EditorOnly` objects before NDMF removes them.

## 0.1.0 - 2026-12-30

### Added
- Non-destructive NDMF (`BuildPhase.Resolving`, before Modular Avatar) Prefab Variant diff mixing (`VariantMixinComponent`, `VariantMixinPlugin`, `VariantMixinPass`).
- Direct Prefab asset analysis (`SourceValidator`, `DiffAnalyzer`, `PlanValidator`) with strict Base-relative `HierarchyLocator` (no 0th-element fallback, supports same-name siblings and renamed bones).
- Added GameObject subtree transplantation (preserving inactive `activeSelf` state) and Added Component transplantation (`RequireComponent` reuse and excluded-component conflict revocation).
- Cycle-safe `SerializedProperty` reference remapping (`ManagedReference` ID 0 cycle protection) and pre-existing vs newly introduced Missing Reference discrimination.
- Explicit sanitization (`Sanitizer`) separating standalone component destruction from `EditorOnly` subtree root destruction, avoiding standalone `Transform` destruction and restricting Missing Script removal to cloned GameObjects.
- Per-Mixin transaction rollback on fatal errors and `finally` cleanup of all `VariantMixinComponent` instances.
- Inspector custom UI (`VariantMixinEditor`) with real-time validation HelpBox, non-dirty Diff Preview, and Project context menu (`Create > Variant Mixin > Create Mixin Prefab from Variant`).
- EditMode automated test suite covering 37 test cases including NDMF + Modular Avatar integration and MA-less compatibility.
