namespace Jeomseon.Unity.Addressables.Ownership
{
    public sealed class ManagedAssetAttribute : Jeomseon.Unity.Ownership.ManagedResourceAttribute
    {
        /// <summary>Staging-only AutoLoad opt-in; requires its generated host integration.</summary>
        public bool AutoLoad { get; set; }
    }
}
