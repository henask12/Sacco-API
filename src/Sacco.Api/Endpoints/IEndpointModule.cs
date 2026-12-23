namespace Sacco.Api.Endpoints;

/// <summary>
/// A module's endpoints. Register an implementation in DI; <see cref="Surfaces.MapSurfaces"/> maps every module into
/// the three surface groups, so each endpoint lands in exactly one OpenAPI document.
/// </summary>
public interface IEndpointModule
{
    /// <summary>Maps the module's endpoints into the staff (/api/v1), member (/api/v1/me) and platform (/api/v1/platform) groups.</summary>
    void Map(IEndpointRouteBuilder staff, IEndpointRouteBuilder member, IEndpointRouteBuilder platform);

    /// <summary>
    /// Endpoints outside the three surfaces — protocol endpoints such as /.well-known/* and the IAM endpoints (Phase 1A).
    /// They carry no group, so they appear in no OpenAPI document, and get no tenant or transaction filter.
    /// </summary>
    void MapUngrouped(IEndpointRouteBuilder root)
    {
    }
}
