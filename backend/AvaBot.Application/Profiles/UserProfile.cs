using AutoMapper;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.Application.Profiles;

public class UserProfile : Profile
{
    public UserProfile()
    {
        // O hash nunca sai da camada de dados: UserInfo nao tem campo para ele.
        CreateMap<User, UserInfo>()
            // Feature 036: a conta esta confirmada quando email_verified_at nao e nulo.
            .ForMember(d => d.EmailVerified, o => o.MapFrom(s => s.EmailVerifiedAt != null));
    }
}
