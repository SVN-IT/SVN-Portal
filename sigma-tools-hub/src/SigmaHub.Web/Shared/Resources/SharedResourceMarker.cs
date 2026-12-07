// The marker lives in the root namespace on purpose: ResourceManagerStringLocalizerFactory builds the resource name as
// <root namespace>.<ResourcesPath>.<type name relative to root>, so SigmaHub.Web.SharedResource with ResourcesPath
// "Shared/Resources" resolves to SigmaHub.Web.Shared.Resources.SharedResource, the name of the embedded resx (ADR-006).
// The file is NOT named SharedResource.cs: a .cs file next to SharedResource.resx with the same base name makes MSBuild
// name the resx after the class (DependentUpon convention), which breaks that lookup.
namespace SigmaHub.Web;

/// <summary>Marker type for the single shared resource pair SharedResource.resx (vi, neutral) / SharedResource.en.resx.</summary>
public sealed class SharedResource;
