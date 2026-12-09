using System.Text.Json.Serialization;

namespace AvaBot.DTO;

public class UserInfo
{
    [JsonPropertyName("userId")]
    public long UserId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; set; }

    /// <summary>Feature 036: false = conta pendente; o frontend leva a pessoa a /confirmar-email.</summary>
    [JsonPropertyName("emailVerified")]
    public bool EmailVerified { get; set; }
}

public class UserRegisterInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("password")]
    public string Password { get; set; } = string.Empty;
}

public class UserLoginInfo
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("password")]
    public string Password { get; set; } = string.Empty;
}

public class UserUpdateInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}

public class UserPasswordChangeInfo
{
    [JsonPropertyName("currentPassword")]
    public string CurrentPassword { get; set; } = string.Empty;

    [JsonPropertyName("newPassword")]
    public string NewPassword { get; set; } = string.Empty;
}

public class AuthResultInfo
{
    [JsonPropertyName("token")]
    public string Token { get; set; } = string.Empty;

    [JsonPropertyName("expiresAt")]
    public DateTime ExpiresAt { get; set; }

    [JsonPropertyName("user")]
    public UserInfo User { get; set; } = new();
}

/// <summary>Pedido de recuperacao de senha (feature 025).</summary>
public class ForgotPasswordInfo
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;
}

/// <summary>Senha nova com o token do link de recuperacao (feature 025).</summary>
public class ResetPasswordInfo
{
    [JsonPropertyName("token")]
    public string Token { get; set; } = string.Empty;

    [JsonPropertyName("newPassword")]
    public string NewPassword { get; set; } = string.Empty;
}

/// <summary>Feature 036: codigo de 6 digitos recebido por e-mail.</summary>
public class EmailVerificationConfirmInfo
{
    [JsonPropertyName("code")]
    public string Code { get; set; } = string.Empty;
}

/// <summary>Feature 036: troca do e-mail de uma conta pendente.</summary>
public class EmailVerificationChangeEmailInfo
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;
}

/// <summary>Feature 036: situacao da confirmacao (GET auth/email-verification).</summary>
public class EmailVerificationStatusInfo
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("emailVerified")]
    public bool EmailVerified { get; set; }

    /// <summary>Quando o reenvio fica disponivel (limites de 60 s e de 5 por hora). Nulo = disponivel agora.</summary>
    [JsonPropertyName("resendAvailableAt")]
    public DateTime? ResendAvailableAt { get; set; }

    /// <summary>Validade do codigo vigente. Nulo = nao ha codigo vigente.</summary>
    [JsonPropertyName("expiresAt")]
    public DateTime? ExpiresAt { get; set; }
}

/// <summary>Feature 036: resultado de um envio do codigo, e os dados do 429 (so resendAvailableAt).</summary>
public class EmailVerificationSendInfo
{
    [JsonPropertyName("resendAvailableAt")]
    public DateTime ResendAvailableAt { get; set; }

    [JsonPropertyName("expiresAt")]
    public DateTime? ExpiresAt { get; set; }
}

/// <summary>Feature 036: resposta da troca de e-mail (usuario com o e-mail novo e o envio do codigo).</summary>
public class EmailVerificationChangeEmailResultInfo
{
    [JsonPropertyName("user")]
    public UserInfo User { get; set; } = new();

    [JsonPropertyName("resendAvailableAt")]
    public DateTime ResendAvailableAt { get; set; }

    [JsonPropertyName("expiresAt")]
    public DateTime? ExpiresAt { get; set; }
}

/// <summary>Feature 036: dados do 400 de codigo errado, vencido ou invalidado.</summary>
public class EmailVerificationFailureInfo
{
    [JsonPropertyName("attemptsLeft")]
    public int AttemptsLeft { get; set; }

    [JsonPropertyName("requiresNewCode")]
    public bool RequiresNewCode { get; set; }
}
