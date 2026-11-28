using AutoMapper;
using Money.Management.Entities;
using Money.Management.Services.Organisations.Dtos;

namespace Money.Management.Profiles
{
    public class OrganisationApplicationAutoMapperProfile : Profile
    {
        public OrganisationApplicationAutoMapperProfile()
        {
            // Calculated figures are filled in by the services from the transaction rows.
            CreateMap<Organisation, OrganisationDto>()
                .ForMember(d => d.ContributionCount, o => o.Ignore())
                .ForMember(d => d.TotalCollected, o => o.Ignore())
                .ForMember(d => d.TotalExpenses, o => o.Ignore())
                .ForMember(d => d.AvailableBalance, o => o.Ignore())
                .ForMember(d => d.HasFinancialHistory, o => o.Ignore());

            CreateMap<Contribution, ContributionDto>()
                .ForMember(d => d.OrganisationName, o => o.Ignore())
                .ForMember(d => d.Financials, o => o.Ignore())
                .ForMember(d => d.HasFinancialHistory, o => o.Ignore());

            CreateMap<ContributionPayment, ContributionPaymentDto>()
                .ForMember(d => d.RecordedByName, o => o.Ignore())
                .ForMember(d => d.ReversedByName, o => o.Ignore());

            CreateMap<ContributionExpense, ContributionExpenseDto>()
                .ForMember(d => d.RecordedByName, o => o.Ignore())
                .ForMember(d => d.ReversedByName, o => o.Ignore());
        }
    }
}
