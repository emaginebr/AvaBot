namespace AvaBot.Application.Services;

/// <summary>Feature 036: limite de envio do codigo (60 s entre envios ou 5 por hora). Vira 429.</summary>
public class EmailVerificationRateLimitException : Exception
{
    public EmailVerificationRateLimitException(string message, DateTime resendAvailableAt) : base(message)
    {
        ResendAvailableAt = resendAvailableAt;
    }

    public DateTime ResendAvailableAt { get; }
}

/// <summary>Feature 036: codigo errado, vencido ou invalidado. Vira 400 com as tentativas restantes.</summary>
public class InvalidEmailVerificationCodeException : Exception
{
    public InvalidEmailVerificationCodeException(int attemptsLeft, bool requiresNewCode)
        : base(EmailVerificationService.InvalidCodeMessage)
    {
        AttemptsLeft = attemptsLeft;
        RequiresNewCode = requiresNewCode;
    }

    public int AttemptsLeft { get; }
    public bool RequiresNewCode { get; }
}

/// <summary>Feature 036: a conta ja tem o e-mail confirmado. Vira 409.</summary>
public class EmailAlreadyVerifiedException : Exception
{
    public EmailAlreadyVerifiedException() : base(EmailVerificationService.AlreadyVerifiedMessage) { }
}

/// <summary>Feature 036: o e-mail novo ja pertence a outra conta. Vira 409.</summary>
public class EmailInUseException : Exception
{
    public EmailInUseException() : base(EmailVerificationService.EmailInUseMessage) { }
}

/// <summary>Feature 036: o codigo nao entrou na fila de envio. O reenvio continua disponivel.</summary>
public class EmailVerificationSendFailedException : Exception
{
    public EmailVerificationSendFailedException() : base(EmailVerificationService.SendFailedMessage) { }
}
