namespace Sacco.Api.Endpoints;

/// <summary>
/// A module's endpoints. Register an implementation in DI; <see cref="Surfaces.MapSurfaces"/> maps every module into
/// the three surface groups, so each endpoint lands in exactly one OpenAPI document.
/// </summary>
public interface IEndpointModule
{
    /// <summary>Maps the module's endpoints into the staff (/api/v1), member (/api/v1/me) and platform (/api/v1/platform) groups.</summary>
    void Map(IEndpointRouteBuilder staff, IEndpointRouteBuilder member, IEndpointRouteBuilder platform);
}
