using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VariantMixin.Runtime;

namespace VariantMixin.Editor.Models
{
    internal sealed class BaseNodeMapping
    {
        public GameObject SourceGo;
        public GameObject BaseGo;
        public NodeLocator Locator;
    }

    internal sealed class BaseComponentMapping
    {
        public Component SourceComp;
        public Component BaseComp;
        public ComponentLocator Locator;
    }

    internal sealed class SubtreePreScanSummary
    {
        public readonly List<Component> ExcludedComponents = new();
        public readonly List<GameObject> EditorOnlyDescendants = new();
        public readonly List<GameObject> MissingScriptGameObjects = new();
        public int MissingScriptCount;
    }

    internal sealed class AddedSubtreeTask
    {
        public GameObject SourceSubtreeRoot;
        public NodeLocator ParentLocator;
        public SubtreePreScanSummary PreScanSummary;
    }

    internal sealed class AddedComponentTask
    {
        public Component SourceComponent;
        public NodeLocator TargetNodeLocator;
    }

    internal enum ExclusionReason
    {
        ExcludedComponent,
        EditorOnly,
        MissingScript
    }

    internal sealed class ExcludedItemRecord
    {
        public Object Subject;
        public ExclusionReason Reason;
        public string Message;
    }

    // Read from the original marker, never from a clone scheduled for sanitization.
    internal sealed class MixinSettings
    {
        public readonly VariantMixinComponent Subject;
        public readonly GameObject SourceVariant;
        public readonly GameObject BasePrefab;
        public readonly bool ApplyAddedGameObjects;
        public readonly bool ApplyAddedComponents;
        public readonly MissingReferencePolicy MissingReferencePolicy;
        public readonly int Priority;
        public readonly bool ApplyPropertyModifications;
        public readonly ConflictPolicy PropertyConflictPolicy;
        public readonly bool IncludeAvatarDescriptorModifications;

        public MixinSettings(VariantMixinComponent mixin)
        {
            Subject = mixin;
            SourceVariant = mixin.sourceVariant;
            BasePrefab = mixin.basePrefab;
            ApplyAddedGameObjects = mixin.applyAddedGameObjects;
            ApplyAddedComponents = mixin.applyAddedComponents;
            MissingReferencePolicy = mixin.missingReferencePolicy;
            Priority = mixin.priority;
            ApplyPropertyModifications = mixin.applyPropertyModifications;
            PropertyConflictPolicy = mixin.propertyConflictPolicy;
            IncludeAvatarDescriptorModifications = mixin.includeAvatarDescriptorModifications;
        }
    }

    internal sealed class MixinPlan
    {
        public MixinSettings Settings;
        public GameObject SourceVariant => Settings.SourceVariant;
        public GameObject ResolvedBase;
        public string BaseAssetPath;
        public readonly List<BaseNodeMapping> BaseNodeMappings = new();
        public readonly List<BaseComponentMapping> BaseComponentMappings = new();
        public readonly List<AddedSubtreeTask> AddedSubtrees = new();
        public readonly List<AddedComponentTask> AddedComponents = new();
        // Both kinds share one source hierarchy order. A null subtree denotes a Base node.
        public readonly List<(MixinSettings Settings, GameObject SubtreeRoot)> NestedMixins = new();
        public readonly List<ExcludedItemRecord> ExcludedItems = new();
        public readonly List<string> AnalysisWarnings = new();
    }

    internal enum SubtreeStatus
    {
        OK,
        MissingParent,
        NameConflict
    }

    internal sealed class ValidatedSubtreeTask
    {
        public AddedSubtreeTask Task;
        public GameObject TargetParent;
        public SubtreeStatus Status;
        public string WarningMessage;
    }

    internal sealed class ValidatedComponentTask
    {
        public AddedComponentTask Task;
        public GameObject TargetGo;
        public bool IsResolved => TargetGo != null;
        public string WarningMessage;
    }

    internal sealed class ValidatedMixinPlan
    {
        public MixinPlan Plan;
        // References on the source variant point to source objects, even when inherited.
        public readonly Dictionary<GameObject, GameObject> ResolvedBaseNodes = new();
        public readonly Dictionary<Component, Component> ResolvedBaseComponents = new();
        public readonly List<ValidatedSubtreeTask> SubtreeTasks = new();
        public readonly List<ValidatedComponentTask> ComponentTasks = new();
        public readonly List<PropertyChange> PropertyChanges = new();
        public readonly List<MixinSettings> NestedMixins = new();
        public readonly List<string> Warnings = new();
    }

    internal sealed class PropertyChange
    {
        public Object Source;
        public Object Target;
        public string Path;
        public string Location;
        public ConflictPolicy? Conflict;
        public bool ShouldApply => Conflict == null || Conflict == ConflictPolicy.PreferSource;
        public override string ToString() =>
            $"[{(Conflict.HasValue ? "競合・" + Conflict : "適用")}] {Location} / {Path}";
    }

    internal sealed class MixinTransaction : System.IDisposable
    {
        // A single log preserves creation order even when both kinds are interleaved.
        private readonly List<Object> _created = new List<Object>();
        private readonly List<(SerializedObject Before, string[] Paths, Dictionary<string, object> Graphs)> _snapshots = new();

        public IEnumerable<GameObject> CreatedSubtreeRoots => _created.OfType<GameObject>();
        public IEnumerable<Component> CreatedComponents => _created.OfType<Component>();

        public void RecordSubtreeRoot(GameObject root) => _created.Add(root);
        public void RecordComponent(Component component) => _created.Add(component);

        // Independent serialized streams retain their original values until Update().
        // Restore only the planned fields, never hierarchy or prefab bookkeeping.
        public void RecordProperties(Object target, string[] paths)
        {
            var before = new SerializedObject(target);
            var graphs = new Dictionary<string, object>();
            _snapshots.Add((before, paths, graphs));
            // Unity's property copy cannot restore cycles in replaced managed graphs.
            // Keep their detached roots, including elements of resized arrays.
            foreach (var path in paths)
            {
                using var prop = before.FindProperty(path);
                int depth = prop.depth;
                bool descend;
                do
                {
                    descend = prop.propertyType == SerializedPropertyType.Generic;
                    if (prop.propertyType == SerializedPropertyType.ManagedReference)
                        graphs[prop.propertyPath] = prop.managedReferenceValue;
                } while (prop.Next(descend) && prop.depth > depth);
            }
        }

        public void Rollback()
        {
            for (int i = _snapshots.Count - 1; i >= 0; i--)
            {
                var (before, paths, graphs) = _snapshots[i];
                if (before.targetObject == null) continue;
                using var current = new SerializedObject(before.targetObject);
                foreach (string path in paths)
                {
                    if (graphs.ContainsKey(path)) continue;
                    using var original = before.FindProperty(path);
                    current.CopyFromSerializedProperty(original);
                }
                foreach (var pair in graphs)
                {
                    using var prop = current.FindProperty(pair.Key);
                    prop.managedReferenceValue = pair.Value;
                }
                current.ApplyModifiedPropertiesWithoutUndo();
            }
            Dispose();
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                var obj = _created[i];
                if (obj != null)
                {
                    Object.DestroyImmediate(obj);
                }
            }

            _created.Clear();
        }

        public void Dispose()
        {
            foreach (var snapshot in _snapshots) snapshot.Before.Dispose();
            _snapshots.Clear();
        }
    }
}
