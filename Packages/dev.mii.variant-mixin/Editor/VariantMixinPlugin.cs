using nadena.dev.ndmf;

[assembly: ExportsPlugin(typeof(VariantMixin.Editor.VariantMixinPlugin))]

namespace VariantMixin.Editor
{
    public sealed class VariantMixinPlugin : Plugin<VariantMixinPlugin>
    {
        public override string QualifiedName => "dev.mii.variant-mixin";
        public override string DisplayName => "Variant Mixin";

        protected override void Configure()
        {
            InPhase(BuildPhase.Resolving)
                .BeforePlugin("nadena.dev.modular-avatar")
                .Run(VariantMixinPass.Instance);
        }
    }
}
