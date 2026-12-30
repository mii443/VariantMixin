using System.Collections.Generic;
using System.Linq;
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

    internal sealed class MixinPlan
    {
        public VariantMixinComponent SourceComponent;
        public GameObject SourceVariant;
        public GameObject ResolvedBase;
        public string BaseAssetPath;
        public readonly List<BaseNodeMapping> BaseNodeMappings = new();
        public readonly List<BaseComponentMapping> BaseComponentMappings = new();
        public readonly List<AddedSubtreeTask> AddedSubtrees = new();
        public readonly List<AddedComponentTask> AddedComponents = new();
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
        public readonly List<string> Warnings = new();
    }

    internal sealed class MixinTransaction
    {
        // A single log preserves creation order even when both kinds are interleaved.
        private readonly List<Object> _created = new List<Object>();

        public IEnumerable<GameObject> CreatedSubtreeRoots => _created.OfType<GameObject>();
        public IEnumerable<Component> CreatedComponents => _created.OfType<Component>();

        public void RecordSubtreeRoot(GameObject root) => _created.Add(root);
        public void RecordComponent(Component component) => _created.Add(component);

        public void Rollback()
        {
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
    }
}
