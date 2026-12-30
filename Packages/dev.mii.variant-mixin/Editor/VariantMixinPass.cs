using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.ndmf;
using nadena.dev.ndmf.localization;
using UnityEditor;
using UnityEngine;
using VariantMixin.Editor.Models;
using VariantMixin.Editor.Pipeline;
using VariantMixin.Runtime;
using Object = UnityEngine.Object;

namespace VariantMixin.Editor
{
    internal sealed class VariantMixinPass : Pass<VariantMixinPass>
    {
        private const int MaxDepth = 8;

        protected override void Execute(BuildContext context)
        {
            var avatarRoot = context.AvatarRootObject;
            var activeSourceGuids = new HashSet<string>();
            var modifiedComponents = new List<(Component, string[])>();
            var appliedSources = new List<GameObject>();
            var transactions = new List<MixinTransaction>();
            try
            {
                // OrderBy is stable, so ties retain the hierarchy traversal order.
                var mixins = avatarRoot.GetComponentsInChildren<VariantMixinComponent>(true)
                    .Where(mixin => mixin.enabled && mixin.gameObject.activeInHierarchy &&
                                    !ExclusionRules.IsEditorOnly(mixin.transform, context.AvatarRootTransform))
                    .OrderBy(mixin => mixin.priority)
                    .ToArray();

                foreach (var mixin in mixins)
                {
                    // Descendants share the top-level rollback log, but each gets its own remapping state.
                    var transaction = new MixinTransaction();
                    transactions.Add(transaction);
                    bool committed = false;
                    try
                    {
                        if (!ApplyMixin(new MixinSettings(mixin), transaction, 0)) return;
                        committed = true;
                    }
                    catch (Exception exception)
                    {
                        ErrorReport.ReportException(exception);
                        return;
                    }
                    finally
                    {
                        if (!committed) transaction.Rollback();
                    }
                }

                // A cross-source leak can only be detected once all nested branches ran.
                if (!ResultValidator.ValidateFinal(modifiedComponents, appliedSources))
                    for (int i = transactions.Count - 1; i >= 0; i--) transactions[i].Rollback();
            }
            finally
            {
                foreach (var transaction in transactions) transaction.Dispose();
                CleanupMixinComponents(context);
            }

            bool ApplyMixin(MixinSettings mixin, MixinTransaction transaction, int depth)
            {
                if (depth > MaxDepth)
                {
                    VariantMixinErrorReport.Error(
                        $"「{mixin.SourceVariant.name}」でネスト Mixin の最大再帰深度 {MaxDepth} を超えました。", mixin.Subject);
                    return false;
                }

                var source = SourceValidator.Validate(mixin.SourceVariant, mixin.BasePrefab);
                if (!source.IsValid)
                {
                    VariantMixinErrorReport.Error(source.Message, mixin.Subject);
                    return false;
                }

                var guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(mixin.SourceVariant));
                if (!activeSourceGuids.Add(guid))
                {
                    VariantMixinErrorReport.Error(
                        $"ネスト Mixin の適用元「{mixin.SourceVariant.name}」が循環しています。", mixin.Subject);
                    return false;
                }

                try
                {
                    var plan = DiffAnalyzer.Analyze(mixin, source);
                    var validated = PlanValidator.Validate(plan, avatarRoot);
                    foreach (var warning in validated.Warnings)
                        VariantMixinErrorReport.Warning(warning, mixin.Subject);

                    var state = new MixinApplyState(transaction);
                    if (!DiffApplier.Apply(validated, state) ||
                        !ReferenceRemapper.Remap(state, plan.SourceVariant, mixin.MissingReferencePolicy) ||
                        !Sanitizer.Sanitize(state) ||
                        !ResultValidator.ValidateMixin(state, plan.SourceVariant)) return false;

                    foreach (var component in state.RemappingTargets)
                        modifiedComponents.Add((component, state.PathsFor(component)));
                    appliedSources.Add(plan.SourceVariant);
                    foreach (var child in validated.NestedMixins)
                        if (!ApplyMixin(child, transaction, depth + 1)) return false;
                    return true;
                }
                finally
                {
                    activeSourceGuids.Remove(guid);
                }
            }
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
