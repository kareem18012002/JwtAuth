using FluentValidation;
using JwtAuth.Application.DTOs;

namespace JwtAuth.Application.Validators;

public sealed class GoogleLoginRequestValidator : AbstractValidator<GoogleLoginRequest>
{
    public GoogleLoginRequestValidator() => RuleFor(x => x.IdToken).NotEmpty();
}
