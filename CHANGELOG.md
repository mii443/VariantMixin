# Changelog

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
