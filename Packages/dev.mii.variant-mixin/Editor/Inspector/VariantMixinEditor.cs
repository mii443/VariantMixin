using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VariantMixin.Editor.Models;
using VariantMixin.Editor.Pipeline;
using VariantMixin.Runtime;
using VRC.SDK3.Avatars.Components;

namespace VariantMixin.Editor
{
    [CustomEditor(typeof(VariantMixinComponent))]
    internal sealed class VariantMixinEditor : UnityEditor.Editor
    {
        internal const string PreviewNote =
            "このプレビューは現在の Hierarchy を基準にしており、先行 Mixin による生成物は反映されません。";

        // Snapshot the displayed rows so repaint never traverses the diff or reads destroyed objects.
        internal sealed class PreviewResult
        {
            public string Note => PreviewNote;
            public readonly string[] AddedGameObjects;
            public readonly string[] AddedComponents;
            public readonly string[] PropertyChanges;
            public readonly string[] PropertyConflicts;
            public readonly string[] NestedMixins;
            public readonly string[] Exclusions;
            public readonly string[] AnalysisWarnings;
            public readonly string[] ValidationWarnings;

            public PreviewResult(ValidatedMixinPlan validated)
            {
                PropertyChanges = validated.PropertyChanges.Where(c => c.ShouldApply)
                    .Select(c => c.ToString()).ToArray();
                PropertyConflicts = validated.PropertyChanges.Where(c => c.Conflict.HasValue)
                    .Select(c => c.ToString()).ToArray();
                AddedGameObjects = validated.SubtreeTasks.Select(item =>
                {
                    var task = item.Task;
                    var scan = task.PreScanSummary;
                    return $"[{item.Status}] {task.SourceSubtreeRoot.name} → {task.ParentLocator}\n" +
                           $"除外コンポーネント {scan.ExcludedComponents.Count} / " +
                           $"EditorOnly {scan.EditorOnlyDescendants.Count} / MissingScript {scan.MissingScriptCount}";
                }).ToArray();
                AddedComponents = validated.ComponentTasks.Select(item =>
                    $"[{(item.IsResolved ? "解決済み" : "親欠損")}] {item.Task.SourceComponent.GetType().Name} " +
                    $"→ {item.Task.TargetNodeLocator}").ToArray();
                NestedMixins = validated.NestedMixins.Select(item =>
                    $"[優先度 {item.Priority}] {item.Subject.gameObject.name} → {item.SourceVariant.name}").ToArray();
                Exclusions = validated.Plan.ExcludedItems.Select(item => item.Message).ToArray();
                AnalysisWarnings = validated.Plan.AnalysisWarnings.ToArray();
                // PlanValidator prepends the analysis warnings to its own warnings.
                ValidationWarnings = validated.Warnings.Skip(AnalysisWarnings.Length).ToArray();
            }
        }

        private PreviewResult _preview;

        private void OnEnable()
        {
            Undo.undoRedoPerformed += ClearPreview;
            EditorApplication.hierarchyChanged += ClearPreview;
            EditorApplication.projectChanged += ClearPreview;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= ClearPreview;
            EditorApplication.hierarchyChanged -= ClearPreview;
            EditorApplication.projectChanged -= ClearPreview;
        }

        private void ClearPreview()
        {
            if (_preview == null) return;
            _preview = null;
            Repaint();
        }

        public override void OnInspectorGUI()
        {
            var mixin = (VariantMixinComponent)target;
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            var variant = serializedObject.FindProperty(nameof(VariantMixinComponent.sourceVariant));
            var basis = serializedObject.FindProperty(nameof(VariantMixinComponent.basePrefab));
            EditorGUILayout.PropertyField(variant);
            EditorGUILayout.PropertyField(basis);
            var source = SourceValidator.Validate(variant.objectReferenceValue as GameObject,
                basis.objectReferenceValue as GameObject);
            if (source.IsValid && basis.objectReferenceValue == null)
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.ObjectField("自動解決した Base", source.ResolvedBase, typeof(GameObject), false);
            }
            if (!source.IsValid)
                EditorGUILayout.HelpBox(source.Message, source.Error == SourceValidationError.MissingSource
                    ? MessageType.Warning : MessageType.Error);

            Field(nameof(VariantMixinComponent.applyAddedGameObjects));
            Field(nameof(VariantMixinComponent.applyAddedComponents));
            Field(nameof(VariantMixinComponent.missingReferencePolicy));
            Field(nameof(VariantMixinComponent.priority));
            var properties = serializedObject.FindProperty(nameof(VariantMixinComponent.applyPropertyModifications));
            EditorGUILayout.PropertyField(properties);
            using (new EditorGUI.DisabledScope(!properties.boolValue))
            {
                Field(nameof(VariantMixinComponent.propertyConflictPolicy));
                Field(nameof(VariantMixinComponent.includeAvatarDescriptorModifications));
            }
            if (EditorGUI.EndChangeCheck() && serializedObject.hasModifiedProperties)
            {
                serializedObject.ApplyModifiedProperties();
                ClearPreview();
            }

            var avatar = mixin.GetComponentInParent<VRCAvatarDescriptor>(true);
            if (avatar == null)
            {
                bool prefab = EditorUtility.IsPersistent(mixin) || PrefabStageUtility.GetPrefabStage(mixin.gameObject) != null;
                EditorGUILayout.HelpBox("プレビューするには VRCAvatarDescriptor のあるアバターの配下に配置してください。",
                    prefab ? MessageType.Info : MessageType.Warning);
            }
            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(!source.IsValid || avatar == null))
                if (GUILayout.Button("Preview Diff")) RunPreview();

            EditorGUILayout.HelpBox(PreviewNote, MessageType.Info);
            if (_preview == null || !source.IsValid || avatar == null) return;
            DrawRows("Added GameObjects", _preview.AddedGameObjects);
            DrawRows("Added Components", _preview.AddedComponents);
            if (mixin.applyPropertyModifications)
            {
                bool abort = _preview.PropertyConflicts.Length > 0 && mixin.propertyConflictPolicy == ConflictPolicy.Error;
                if (abort) EditorGUILayout.HelpBox("競合のため、この Mixin の適用を中断します。", MessageType.Error);
                DrawRows(abort ? "適用中止の変更" : "適用予定のプロパティ", _preview.PropertyChanges);
                DrawRows("プロパティの競合", _preview.PropertyConflicts, true);
            }
            DrawRows("直属のネスト Mixin（適用順）", _preview.NestedMixins);
            DrawRows("除外要素", _preview.Exclusions);
            DrawRows("解析警告", _preview.AnalysisWarnings, true);
            DrawRows("検証警告", _preview.ValidationWarnings, true);
        }

        internal PreviewResult RunPreview()
        {
            var mixin = (VariantMixinComponent)target;
            var source = SourceValidator.Validate(mixin.sourceVariant, mixin.basePrefab);
            var avatar = mixin.GetComponentInParent<VRCAvatarDescriptor>(true);
            _preview = null;
            if (source.IsValid && avatar != null)
            {
                var plan = DiffAnalyzer.Analyze(mixin, source);
                _preview = new PreviewResult(PlanValidator.Validate(plan, avatar.gameObject));
            }
            return _preview;
        }

        private void Field(string name) => EditorGUILayout.PropertyField(serializedObject.FindProperty(name));

        private static void DrawRows(string title, string[] rows, bool warning = false)
        {
            EditorGUILayout.LabelField($"{title} ({rows.Length})", EditorStyles.boldLabel);
            foreach (var row in rows)
            {
                if (warning) EditorGUILayout.HelpBox(row, MessageType.Warning);
                else EditorGUILayout.LabelField(row, EditorStyles.wordWrappedLabel);
            }
        }
    }
}
