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
            // Installers must see the mixed hierarchy before NDMF extracts platform settings.
            InPhase(BuildPhase.FirstChance)
                .BeforePlugin("dev.mii.vrclens-ma-installer")
                .Run(VariantMixinPass.Instance);
        }
    }
}
