using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.ndmf;
using nadena.dev.ndmf.localization;
using UnityEngine;
using VariantMixin.Editor.Pipeline;
using VariantMixin.Runtime;
using Object = UnityEngine.Object;

namespace VariantMixin.Editor
{
    internal sealed class VariantMixinPass : Pass<VariantMixinPass>
    {
        protected override void Execute(BuildContext context)
        {
            var modifiedComponents = new List<Component>();
            var appliedSources = new List<GameObject>();
            try
            {
                // OrderBy is stable, so ties retain the hierarchy traversal order.
                var mixins = context.AvatarRootObject.GetComponentsInChildren<VariantMixinComponent>(true)
                    .Where(mixin => mixin.enabled && mixin.gameObject.activeInHierarchy &&
                                    !IsEditorOnly(mixin.transform, context.AvatarRootTransform))
                    .OrderBy(mixin => mixin.priority)
                    .ToArray();

                foreach (var mixin in mixins)
                {
                    var state = new MixinApplyState();
                    bool committed = false;
                    try
                    {
                        if (!ApplyMixin(mixin, context.AvatarRootObject, state)) return;
                        modifiedComponents.AddRange(state.RemappingTargets);
                        appliedSources.Add(mixin.sourceVariant);
                        committed = true;
                    }
                    catch (Exception exception)
                    {
                        ErrorReport.ReportException(exception);
                        return;
                    }
                    finally
                    {
                        if (!committed) state.Transaction.Rollback();
                    }
                }
            }
            finally
            {
                CleanupMixinComponents(context);
            }

            ResultValidator.ValidateFinal(modifiedComponents, appliedSources);
        }

        // FirstChance runs before NDMF removes EditorOnly subtrees.
        private static bool IsEditorOnly(Transform current, Transform root)
        {
            for (; current != null; current = current.parent)
            {
                if (current.CompareTag("EditorOnly")) return true;
                if (current == root) break;
            }
            return false;
        }

        private static bool ApplyMixin(VariantMixinComponent mixin, GameObject avatarRoot, MixinApplyState state)
        {
            var source = SourceValidator.Validate(mixin.sourceVariant, mixin.basePrefab);
            if (!source.IsValid)
            {
                VariantMixinErrorReport.Error(source.Message, mixin);
                return false;
            }

            var plan = DiffAnalyzer.Analyze(mixin, source);
            var validated = PlanValidator.Validate(plan, avatarRoot);
            foreach (var warning in validated.Warnings)
                VariantMixinErrorReport.Warning(warning, mixin);

            return DiffApplier.Apply(validated, state)
                && ReferenceRemapper.Remap(state, plan.SourceVariant, mixin.missingReferencePolicy)
                && Sanitizer.Sanitize(state)
                && ResultValidator.ValidateMixin(state, plan.SourceVariant);
        }

        private static void CleanupMixinComponents(BuildContext context)
        {
            foreach (var mixin in context.AvatarRootObject.GetComponentsInChildren<VariantMixinComponent>(true))
            {
                Object.DestroyImmediate(mixin);
            }
        }
    }

    internal static class VariantMixinErrorReport
    {
        private const string MessageKey = "VariantMixin.Message";
        private static readonly Localizer Messages = new Localizer("ja", () =>
            new List<(string, Func<string, string>)>
            {
                ("ja", key => key == MessageKey ? "{0}" : null)
            });

        public static void Warning(string message, Object subject = null)
        {
            ErrorReport.ReportError(Messages, ErrorSeverity.NonFatal, MessageKey, message, subject);
        }

        public static void Error(string message, Object subject = null)
        {
            ErrorReport.ReportError(Messages, ErrorSeverity.Error, MessageKey, message, subject);
        }
    }
}
