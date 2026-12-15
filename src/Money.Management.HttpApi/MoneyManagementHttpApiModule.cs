using System.Net;
using Localization.Resources.AbpUi;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Money.Management.Localization;
using Volo.Abp.Account;
using Volo.Abp.SettingManagement;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement.HttpApi;
using Volo.Abp.Localization;
using Volo.Abp.TenantManagement;

namespace Money.Management;

 [DependsOn(
    typeof(MoneyManagementApplicationContractsModule),
    typeof(AbpPermissionManagementHttpApiModule),
    typeof(AbpSettingManagementHttpApiModule),
    typeof(AbpAccountHttpApiModule),
    typeof(AbpIdentityHttpApiModule),
    typeof(AbpTenantManagementHttpApiModule),
    typeof(AbpFeatureManagementHttpApiModule)
    )]
public class MoneyManagementHttpApiModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        ConfigureLocalization();
        ConfigureOrganisationErrorStatusCodes();
    }

    // Organisations/contributions business errors: bad input is 400, a clash with the record's state is 409
    // (ABP's default for business exceptions is 403, which would read as "not allowed" in the UI).
    private void ConfigureOrganisationErrorStatusCodes()
    {
        Configure<AbpExceptionHttpStatusCodeOptions>(options =>
        {
            foreach (var code in MoneyManagementDomainErrorCodes.OrganisationValidationCodes)
                options.Map(code, HttpStatusCode.BadRequest);

            foreach (var code in MoneyManagementDomainErrorCodes.OrganisationConflictCodes)
                options.Map(code, HttpStatusCode.Conflict);

            options.Map(MoneyManagementDomainErrorCodes.ContributorNotFound, HttpStatusCode.NotFound);
            options.Map(MoneyManagementDomainErrorCodes.BorrowerHasOpenLoan, HttpStatusCode.Conflict);
        });
    }

    private void ConfigureLocalization()
    {
        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Get<MoneyManagementResource>()
                .AddBaseTypes(
                    typeof(AbpUiResource)
                );
        });
    }
}
