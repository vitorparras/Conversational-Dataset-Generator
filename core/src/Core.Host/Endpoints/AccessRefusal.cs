namespace Core.Host.Endpoints;

/// <summary>Why a gate refused a request, as the log tells it: a closed set, so nothing of the request but its method and the template of its route goes with it.</summary>
internal enum AccessRefusal
{
    /// <summary>The function of whoever entered does not reach the screen of the route.</summary>
    NotReached,

    /// <summary>The route declares no access, so nobody reaches it.</summary>
    NoAccessDeclared,

    /// <summary>The password of whoever entered was set by another person and must be changed first.</summary>
    PasswordExpired,

    /// <summary>A page was asked of a route that does not exist.</summary>
    NoRoute,

    /// <summary>A request that changes something came from another site.</summary>
    CrossSite,
}
