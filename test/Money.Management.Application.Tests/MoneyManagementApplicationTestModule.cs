using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Hangfire;
using Hangfire.MemoryStorage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Money.Management.EntityFrameworkCore;
using Volo.Abp;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Autofac;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.GlobalFilters;
using Volo.Abp.Modularity;

namespace Money.Management
{
    /// <summary>
    /// Runs the real application services, domain services and EF Core mapping against an in-memory database.
    /// Permissions go through ABP's normal authorization pipeline, decided by <see cref="TestPermissionChecker"/>.
    /// </summary>
    [DependsOn(
        typeof(MoneyManagementApplicationModule),
        typeof(MoneyManagementEntityFrameworkCoreModule),
        typeof(AbpTestBaseModule),
        typeof(AbpAutofacModule)
    )]
    public class MoneyManagementApplicationTestModule : AbpModule
    {
        public override void ConfigureServices(ServiceConfigurationContext context)
        {
            Configure<AbpBackgroundJobOptions>(options => options.IsJobExecutionEnabled = false);
            Configure<AbpBackgroundWorkerOptions>(options => options.IsEnabled = false);

            var databaseName = "MoneyManagementTests-" + Guid.NewGuid();
            Configure<AbpDbContextOptions>(options =>
            {
                options.Configure(ctx => ctx.DbContextOptions
                    .UseInMemoryDatabase(databaseName)
                    .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
            });

            // The in-memory provider can't run ABP's SQL function-based soft-delete filter; use the plain LINQ filter.
            Configure<AbpEfCoreGlobalFilterOptions>(options => options.UseDbFunction = false);

            // The application module starts a Hangfire server; give it in-memory storage instead of SQL Server.
            context.Services.AddHangfire(config => config.UseMemoryStorage());

            context.Services.AddSingleton<TestPermissionChecker>();
            context.Services.Replace(ServiceDescriptor.Singleton<IPermissionChecker>(sp => sp.GetRequiredService<TestPermissionChecker>()));
        }
    }

    /// <summary>Grants every permission except the ones a test denies.</summary>
    public class TestPermissionChecker : IPermissionChecker
    {
        public HashSet<string> Denied { get; } = new();

        public Task<bool> IsGrantedAsync(string name) => Task.FromResult(!Denied.Contains(name));

        public Task<bool> IsGrantedAsync(System.Security.Claims.ClaimsPrincipal? claimsPrincipal, string name) => IsGrantedAsync(name);

        public Task<MultiplePermissionGrantResult> IsGrantedAsync(string[] names) => IsGrantedAsync(null, names);

        public Task<MultiplePermissionGrantResult> IsGrantedAsync(System.Security.Claims.ClaimsPrincipal? claimsPrincipal, string[] names)
        {
            var result = new MultiplePermissionGrantResult();
            foreach (var name in names)
                result.Result[name] = Denied.Contains(name) ? PermissionGrantResult.Prohibited : PermissionGrantResult.Granted;
            return Task.FromResult(result);
        }
    }
}
