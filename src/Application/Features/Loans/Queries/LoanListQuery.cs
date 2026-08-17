using Domain.Dtos;
using Application.Common.Helpers;
using Domain.Repositories.interfaces;
using MediatR;
using Serilog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Features.Loans.Queries
{
    public class LoanListQuery : IRequest<BaseResponse<IQueryable<LoanRequestDto>>>
    {
    }


    public class LoanListQueryHandler : IRequestHandler<LoanListQuery, BaseResponse<IQueryable<LoanRequestDto>>>
    {
        private readonly IUnitOfworkRepository _unitOfWorkRepository;
        private readonly INombaApiService _nombaApiService;
        public LoanListQueryHandler(IUnitOfworkRepository unitOfWorkRepository, INombaApiService _nombaApiService)
        {
            _unitOfWorkRepository = unitOfWorkRepository;
            this._nombaApiService = _nombaApiService;
        }

        public async Task<BaseResponse<IQueryable<LoanRequestDto>>> Handle(LoanListQuery request, CancellationToken cancellationToken)
        {
            try
            {

                //Todo: Implement pagination and filtering in the future if needed
                var loanRequests = _unitOfWorkRepository.LoanRequestRepository.GetAllInitiatedRequests();

                return new BaseResponse<IQueryable<LoanRequestDto>>
                {
                    success = true,
                    message = "Loan list retrieved successfully.",
                    data = loanRequests
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error retrieving loan list: {@error}", ex.Message);
                return new BaseResponse<IQueryable<LoanRequestDto>>
                {
                    success = false,
                    message = $"An error occurred while retrieving the loan list."
                };
            }
        }
    }
}
