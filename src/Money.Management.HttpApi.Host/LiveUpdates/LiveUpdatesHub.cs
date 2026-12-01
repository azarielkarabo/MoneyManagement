using Microsoft.AspNetCore.Authorization;
using Volo.Abp.AspNetCore.SignalR;

namespace Money.Management.LiveUpdates;

/// <summary>
/// Push channel for dashboards and reports. Clients don't call anything on it; they listen for
/// <see cref="LiveUpdatesHub.DataChangedMethod"/> and refetch whatever the change affects.
/// The access token comes in on the query string (?access_token=), which OpenIddict validation reads by default.
/// </summary>
[Authorize]
[HubRoute(Route)]
public class LiveUpdatesHub : AbpHub
{
    public const string Route = "/signalr-hubs/live-updates";
    public const string DataChangedMethod = "DataChanged";
}
