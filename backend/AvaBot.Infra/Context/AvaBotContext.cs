using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using AvaBot.Domain.Models;
using AvaBot.Domain.Enums;
using AvaBot.DTO;
using NpgsqlTypes;

namespace AvaBot.Infra.Context;

public class AvaBotContext : DbContext
{
    public const string SearchContentProperty = "SearchContent";
    public const string SearchVectorProperty = "SearchVector";

    public AvaBotContext(DbContextOptions<AvaBotContext> options) : base(options) { }

    public DbSet<AgentMember> AgentMembers { get; set; }
    public DbSet<AgentInvite> AgentInvites { get; set; }
    public DbSet<PasswordReset> PasswordResets { get; set; }
    public DbSet<EmailVerificationCode> EmailVerificationCodes { get; set; }
    public DbSet<Agent> Agents { get; set; }
    public DbSet<KnowledgeFile> KnowledgeFiles { get; set; }
    public DbSet<KnowledgeChunk> KnowledgeChunks { get; set; }
    public DbSet<ChatSession> ChatSessions { get; set; }
    public DbSet<ChatMessage> ChatMessages { get; set; }
    public DbSet<TelegramChat> TelegramChats { get; set; }
    public DbSet<AgentPowerBIConfig> AgentPowerBIConfigs { get; set; }
    public DbSet<PowerBIDataset> PowerBIDatasets { get; set; }
    public DbSet<PowerBIQueryLog> PowerBIQueryLogs { get; set; }
    public DbSet<User> Users { get; set; }
    public DbSet<AgentMcpToken> AgentMcpTokens { get; set; }
    public DbSet<AgentFunctionLog> AgentFunctionLogs { get; set; }
    public DbSet<WhatsappContact> WhatsappContacts { get; set; }
    public DbSet<WhatsappAccessRequest> WhatsappAccessRequests { get; set; }
    public DbSet<WhatsappSenderState> WhatsappSenderStates { get; set; }
    public DbSet<AiUsageRecord> AiUsageRecords { get; set; }
    public DbSet<AgentTokenBalance> AgentTokenBalances { get; set; }
    public DbSet<AgentDailyUsage> AgentDailyUsages { get; set; }
    public DbSet<ChatBlock> ChatBlocks { get; set; }
    public DbSet<AgentSecurityChange> AgentSecurityChanges { get; set; }
    public DbSet<AgentPlanChange> AgentPlanChanges { get; set; }
    public DbSet<AgentTokenPack> AgentTokenPacks { get; set; }
    public DbSet<AgentImage> AgentImages { get; set; }
    public DbSet<AgentPurchase> AgentPurchases { get; set; }
    public DbSet<AgentSubscription> AgentSubscriptions { get; set; }
    public DbSet<PaymentEvent> PaymentEvents { get; set; }
    public DbSet<AgentTokenLot> AgentTokenLots { get; set; }
    public DbSet<UserSavedCard> UserSavedCards { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // WhatsappContact (feature 018)
        modelBuilder.Entity<WhatsappContact>(entity =>
        {
            entity.ToTable("avabot_whatsapp_contacts");
            entity.HasKey(e => e.WhatsappContactId).HasName("avabot_whatsapp_contacts_pkey");
            entity.Property(e => e.WhatsappContactId).HasColumnName("whatsapp_contact_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.HasIndex(e => e.AgentId).HasDatabaseName("ix_avabot_whatsapp_contacts_agent_id");
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(120).IsRequired();
            entity.Property(e => e.Phone).HasColumnName("phone").HasMaxLength(30);
            entity.Property(e => e.PhoneNormalized).HasColumnName("phone_normalized").HasMaxLength(15);
            entity.Property(e => e.PhoneMatchKey).HasColumnName("phone_match_key").HasMaxLength(15);
            entity.Property(e => e.WhatsappId).HasColumnName("whatsapp_id").HasMaxLength(80);
            entity.Property(e => e.Source).HasColumnName("source").HasDefaultValue(WhatsappContactSource.Manual).IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.HasIndex(e => new { e.AgentId, e.PhoneMatchKey })
                .IsUnique()
                .HasDatabaseName("avabot_whatsapp_contacts_agent_phone_key")
                .HasFilter("phone_match_key IS NOT NULL");
            entity.HasIndex(e => new { e.AgentId, e.WhatsappId })
                .IsUnique()
                .HasDatabaseName("avabot_whatsapp_contacts_agent_wid_key")
                .HasFilter("whatsapp_id IS NOT NULL");

            entity.HasOne(e => e.Agent)
                .WithMany(a => a.WhatsappContacts)
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_whatsapp_contacts")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // WhatsappAccessRequest (feature 018)
        modelBuilder.Entity<WhatsappAccessRequest>(entity =>
        {
            entity.ToTable("avabot_whatsapp_access_requests");
            entity.HasKey(e => e.WhatsappAccessRequestId).HasName("avabot_whatsapp_access_requests_pkey");
            entity.Property(e => e.WhatsappAccessRequestId).HasColumnName("whatsapp_access_request_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.Property(e => e.WhatsappId).HasColumnName("whatsapp_id").HasMaxLength(80).IsRequired();
            entity.Property(e => e.PhoneNormalized).HasColumnName("phone_normalized").HasMaxLength(15);
            entity.Property(e => e.PhoneMatchKey).HasColumnName("phone_match_key").HasMaxLength(15);
            entity.Property(e => e.ProfileName).HasColumnName("profile_name").HasMaxLength(120);
            entity.Property(e => e.Status).HasColumnName("status").HasDefaultValue(WhatsappAccessRequestStatus.Pending).IsRequired();
            entity.Property(e => e.RequestedAt).HasColumnName("requested_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.DecidedAt).HasColumnName("decided_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.DecidedByUserId).HasColumnName("decided_by_user_id");
            entity.Property(e => e.WhatsappContactId).HasColumnName("whatsapp_contact_id");
            entity.HasIndex(e => new { e.AgentId, e.Status }).HasDatabaseName("ix_avabot_whatsapp_access_requests_agent_status");
            entity.HasIndex(e => new { e.AgentId, e.WhatsappId })
                .IsUnique()
                .HasDatabaseName("avabot_whatsapp_access_requests_pending_key")
                .HasFilter("status = 1");

            entity.HasOne(e => e.Agent)
                .WithMany(a => a.WhatsappAccessRequests)
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_whatsapp_access_requests")
                .OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasOne(e => e.DecidedByUser)
                .WithMany()
                .HasForeignKey(e => e.DecidedByUserId)
                .HasConstraintName("avabot_fk_users_whatsapp_access_requests")
                .OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasOne(e => e.WhatsappContact)
                .WithMany()
                .HasForeignKey(e => e.WhatsappContactId)
                .HasConstraintName("avabot_fk_whatsapp_contacts_access_requests")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // WhatsappSenderState (feature 018)
        modelBuilder.Entity<WhatsappSenderState>(entity =>
        {
            entity.ToTable("avabot_whatsapp_sender_states");
            entity.HasKey(e => e.WhatsappSenderStateId).HasName("avabot_whatsapp_sender_states_pkey");
            entity.Property(e => e.WhatsappSenderStateId).HasColumnName("whatsapp_sender_state_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.Property(e => e.WhatsappId).HasColumnName("whatsapp_id").HasMaxLength(80).IsRequired();
            entity.Property(e => e.LastAutoReplyAt).HasColumnName("last_auto_reply_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.OfferSentAt).HasColumnName("offer_sent_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.HasIndex(e => new { e.AgentId, e.WhatsappId })
                .IsUnique()
                .HasDatabaseName("avabot_whatsapp_sender_states_agent_wid_key");

            entity.HasOne(e => e.Agent)
                .WithMany()
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_whatsapp_sender_states")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // AgentMcpToken (feature 029): token de acesso MCP de um agente, so o hash.
        modelBuilder.Entity<AgentMcpToken>(entity =>
        {
            entity.ToTable("avabot_agent_mcp_tokens");
            entity.HasKey(e => e.AgentMcpTokenId).HasName("avabot_agent_mcp_tokens_pkey");
            entity.Property(e => e.AgentMcpTokenId).HasColumnName("agent_mcp_token_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
            entity.Property(e => e.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
            entity.HasIndex(e => e.TokenHash).IsUnique().HasDatabaseName("ix_agent_mcp_tokens_hash");
            entity.Property(e => e.TokenPrefix).HasColumnName("token_prefix").HasMaxLength(8).IsRequired();
            entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id");
            entity.Property(e => e.Status).HasColumnName("status").HasDefaultValue(1).IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.LastUsedAt).HasColumnName("last_used_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.RevokedAt).HasColumnName("revoked_at").HasColumnType("timestamp without time zone");
            entity.HasIndex(e => new { e.AgentId, e.Status }).HasDatabaseName("ix_agent_mcp_tokens_agent_status");
            entity.Ignore(e => e.IsActive);

            entity.HasOne(e => e.Agent)
                .WithMany()
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("fk_agent_mcp_token_agent")
                .OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.CreatedBy)
                .WithMany()
                .HasForeignKey(e => e.CreatedByUserId)
                .HasConstraintName("fk_agent_mcp_token_user")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // AgentFunctionLog (feature 029): registro de uso das funcoes do agente (90 dias).
        modelBuilder.Entity<AgentFunctionLog>(entity =>
        {
            entity.ToTable("avabot_agent_function_logs");
            entity.HasKey(e => e.AgentFunctionLogId).HasName("avabot_agent_function_logs_pkey");
            entity.Property(e => e.AgentFunctionLogId).HasColumnName("agent_function_log_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.Property(e => e.FunctionName).HasColumnName("function_name").HasMaxLength(AgentFunctionLog.FunctionNameMaxLength).IsRequired();
            entity.Property(e => e.Source).HasColumnName("source").IsRequired();
            entity.Property(e => e.AgentMcpTokenId).HasColumnName("agent_mcp_token_id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.Success).HasColumnName("success").IsRequired();
            entity.Property(e => e.ErrorMessage).HasColumnName("error_message").HasMaxLength(AgentFunctionLog.ErrorMessageMaxLength);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.HasIndex(e => new { e.AgentId, e.CreatedAt }).HasDatabaseName("ix_agent_function_logs_agent_created");

            entity.HasOne(e => e.Agent)
                .WithMany()
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("fk_agent_function_log_agent")
                .OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.Token)
                .WithMany()
                .HasForeignKey(e => e.AgentMcpTokenId)
                .HasConstraintName("fk_agent_function_log_token")
                .OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_agent_function_log_user")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // User
        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("avabot_users");
            entity.HasKey(e => e.UserId).HasName("avabot_users_pkey");
            entity.Property(e => e.UserId).HasColumnName("user_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(260).IsRequired();
            entity.Property(e => e.Email).HasColumnName("email").HasMaxLength(260).IsRequired();
            entity.HasIndex(e => e.Email).IsUnique().HasDatabaseName("avabot_users_email_key");
            entity.Property(e => e.PasswordHash).HasColumnName("password_hash").HasMaxLength(500).IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").HasDefaultValue(1).IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp without time zone").IsRequired();
            // Feature 032: dados do pagador (so digitos) e cliente no provedor de pagamentos.
            entity.Property(e => e.CpfCnpj).HasColumnName("cpf_cnpj").HasMaxLength(14);
            entity.Property(e => e.GatewayCustomerId).HasColumnName("gateway_customer_id").HasMaxLength(40);
            // Feature 036: nula = e-mail nao confirmado.
            entity.Property(e => e.EmailVerifiedAt).HasColumnName("email_verified_at").HasColumnType("timestamp without time zone");
            entity.Ignore(e => e.IsActive);
            entity.Ignore(e => e.IsEmailVerified);
        });

        // Agent
        modelBuilder.Entity<Agent>(entity =>
        {
            entity.ToTable("avabot_agents");
            entity.HasKey(e => e.AgentId).HasName("avabot_agents_pkey");
            entity.Property(e => e.AgentId).HasColumnName("agent_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(260).IsRequired();
            entity.Property(e => e.Slug).HasColumnName("slug").HasMaxLength(260).IsRequired();
            entity.HasIndex(e => e.Slug).IsUnique().HasDatabaseName("avabot_agents_slug_key");
            entity.Property(e => e.Description).HasColumnName("description").HasColumnType("text");
            entity.Property(e => e.SystemPrompt).HasColumnName("system_prompt").HasColumnType("text").IsRequired();
            entity.Property(e => e.ChatModel).HasColumnName("chat_model").HasMaxLength(100).HasDefaultValue("gpt-4o").IsRequired();
            entity.Property(e => e.AiApiKeyEncrypted).HasColumnName("ai_api_key_encrypted").HasMaxLength(1000);
            // Feature 027: modelo de IA do agente.
            entity.Property(e => e.AiMode).HasColumnName("ai_mode").HasDefaultValue(AiMode.AvaBot).IsRequired();
            entity.Property(e => e.AiProvider).HasColumnName("ai_provider");
            entity.Property(e => e.AiApiFormat).HasColumnName("ai_api_format");
            entity.Property(e => e.AiBaseUrl).HasColumnName("ai_base_url").HasMaxLength(300);
            entity.Property(e => e.Status).HasColumnName("status").HasDefaultValue(1).IsRequired();
            entity.Property(e => e.CollectName).HasColumnName("collect_name").HasDefaultValue(false).IsRequired();
            entity.Property(e => e.CollectEmail).HasColumnName("collect_email").HasDefaultValue(false).IsRequired();
            entity.Property(e => e.CollectPhone).HasColumnName("collect_phone").HasDefaultValue(false).IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.TelegramBotName).HasColumnName("telegram_bot_name").HasMaxLength(260);
            entity.Property(e => e.TelegramBotToken).HasColumnName("telegram_bot_token").HasMaxLength(260);
            entity.Property(e => e.TelegramWebhookSecret).HasColumnName("telegram_webhook_secret").HasMaxLength(260);
            entity.HasIndex(e => e.TelegramBotToken)
                .IsUnique()
                .HasDatabaseName("ix_avabot_agents_telegram_bot_token")
                .HasFilter("telegram_bot_token IS NOT NULL");
            entity.Property(e => e.WhatsappToken).HasColumnName("whatsapp_token").HasMaxLength(260);
            entity.HasIndex(e => e.WhatsappToken)
                .IsUnique()
                .HasDatabaseName("ix_avabot_agents_whatsapp_token")
                .HasFilter("whatsapp_token IS NOT NULL");
            // Controle de acesso do WhatsApp (feature 018)
            entity.Property(e => e.WhatsappAccessMode).HasColumnName("whatsapp_access_mode").HasDefaultValue(WhatsappAccessMode.All).IsRequired();
            entity.Property(e => e.WhatsappOfferMessage).HasColumnName("whatsapp_offer_message").HasMaxLength(500);
            entity.Property(e => e.WhatsappConfirmationMessage).HasColumnName("whatsapp_confirmation_message").HasMaxLength(500);
            entity.Property(e => e.WhatsappWaitingMessage).HasColumnName("whatsapp_waiting_message").HasMaxLength(500);
            entity.Property(e => e.WhatsappDeclinedMessage).HasColumnName("whatsapp_declined_message").HasMaxLength(500);
            entity.Property(e => e.PowerBIEnabled).HasColumnName("powerbi_enabled").HasDefaultValue(false).IsRequired();
            entity.Property(e => e.OwnerUserId).HasColumnName("owner_user_id");
            entity.HasIndex(e => e.OwnerUserId).HasDatabaseName("ix_avabot_agents_owner_user_id");
            // Feature 028: plano do agente (catalogo na configuracao). Feature 033: o saldo avulso saiu (lotes).
            entity.Property(e => e.PlanKey).HasColumnName("plan_key").HasMaxLength(40).HasDefaultValue(PlanKeys.Max).IsRequired();
            entity.Property(e => e.BillingCycle).HasColumnName("billing_cycle").HasDefaultValue(BillingCycle.Monthly).IsRequired();
            entity.Property(e => e.PlanStartedAt).HasColumnName("plan_started_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.PlanRenewsAt).HasColumnName("plan_renews_at").HasColumnType("timestamp without time zone").IsRequired();
            // Feature 030: chave da imagem pronta (nula = sem imagem pronta).
            entity.Property(e => e.ImagePreset).HasColumnName("image_preset").HasMaxLength(40);
            // Feature 039: aparencia do widget (nulo em cor/mensagem = padrao).
            entity.Property(e => e.WidgetColor).HasColumnName("widget_color").HasMaxLength(7);
            entity.Property(e => e.WidgetAvatarStyle).HasColumnName("widget_avatar_style").HasColumnType("smallint")
                .HasConversion<short>().HasDefaultValue(AgentWidgetAvatarStyle.Large).IsRequired();
            entity.Property(e => e.WidgetAllowClose).HasColumnName("widget_allow_close").HasDefaultValue(false).IsRequired();
            entity.Property(e => e.WidgetGreeting).HasColumnName("widget_greeting").HasMaxLength(120);
            // Feature 040: teto diario do canal publico e segredo do webhook do WhatsApp.
            entity.Property(e => e.DailyPublicCapPercent).HasColumnName("daily_public_cap_percent");
            entity.Property(e => e.WhatsappWebhookSecret).HasColumnName("whatsapp_webhook_secret").HasMaxLength(64);
            entity.Property(e => e.QuestionsPerMinute).HasColumnName("questions_per_minute");
            entity.Property(e => e.QuestionsPerSession).HasColumnName("questions_per_session");
            entity.Property(e => e.SessionsPerHourPerOrigin).HasColumnName("sessions_per_hour_per_origin");
            entity.Property(e => e.ConnectionsPerOrigin).HasColumnName("connections_per_origin");
            entity.Property(e => e.MessagesPerMinutePerContact).HasColumnName("messages_per_minute_per_contact");

            entity.HasOne(e => e.Owner)
                .WithMany(u => u.Agents)
                .HasForeignKey(e => e.OwnerUserId)
                .HasConstraintName("avabot_fk_users_agents")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // AgentPlanChange (feature 028): historico de planos do agente.
        modelBuilder.Entity<AgentPlanChange>(entity =>
        {
            entity.ToTable("avabot_agent_plan_changes");
            entity.HasKey(e => e.AgentPlanChangeId).HasName("avabot_agent_plan_changes_pkey");
            entity.Property(e => e.AgentPlanChangeId).HasColumnName("agent_plan_change_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.Property(e => e.FromPlanKey).HasColumnName("from_plan_key").HasMaxLength(40);
            entity.Property(e => e.ToPlanKey).HasColumnName("to_plan_key").HasMaxLength(40).IsRequired();
            entity.Property(e => e.BillingCycle).HasColumnName("billing_cycle").IsRequired();
            entity.Property(e => e.ChangedByUserId).HasColumnName("changed_by_user_id");
            entity.Property(e => e.Reason).HasColumnName("reason").IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.HasIndex(e => new { e.AgentId, e.CreatedAt }).HasDatabaseName("ix_avabot_agent_plan_changes_agent_id_created_at");

            entity.HasOne(e => e.Agent)
                .WithMany(a => a.PlanChanges)
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("fk_agent_plan_change")
                .OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.ChangedBy)
                .WithMany()
                .HasForeignKey(e => e.ChangedByUserId)
                .HasConstraintName("fk_user_agent_plan_change")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // AgentTokenPack (feature 028): pacotes de tokens avulsos.
        modelBuilder.Entity<AgentTokenPack>(entity =>
        {
            entity.ToTable("avabot_agent_token_packs");
            entity.HasKey(e => e.AgentTokenPackId).HasName("avabot_agent_token_packs_pkey");
            entity.Property(e => e.AgentTokenPackId).HasColumnName("agent_token_pack_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.Property(e => e.Tokens).HasColumnName("tokens").IsRequired();
            entity.Property(e => e.AddedByUserId).HasColumnName("added_by_user_id").IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.HasIndex(e => new { e.AgentId, e.CreatedAt }).HasDatabaseName("ix_avabot_agent_token_packs_agent_id_created_at");

            entity.HasOne(e => e.Agent)
                .WithMany(a => a.TokenPacks)
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("fk_agent_token_pack")
                .OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.AddedBy)
                .WithMany()
                .HasForeignKey(e => e.AddedByUserId)
                .HasConstraintName("fk_user_agent_token_pack")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // AgentPurchase (feature 031): historico de compras (trocas de plano e tokens avulsos).
        modelBuilder.Entity<AgentPurchase>(entity =>
        {
            entity.ToTable("avabot_agent_purchases");
            entity.HasKey(e => e.AgentPurchaseId).HasName("avabot_agent_purchases_pkey");
            entity.Property(e => e.AgentPurchaseId).HasColumnName("agent_purchase_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.Property(e => e.Type).HasColumnName("type").IsRequired();
            entity.Property(e => e.FromPlanKey).HasColumnName("from_plan_key").HasMaxLength(40);
            entity.Property(e => e.FromPlanName).HasColumnName("from_plan_name").HasMaxLength(80);
            entity.Property(e => e.ToPlanKey).HasColumnName("to_plan_key").HasMaxLength(40);
            entity.Property(e => e.ToPlanName).HasColumnName("to_plan_name").HasMaxLength(80);
            entity.Property(e => e.BillingCycle).HasColumnName("billing_cycle");
            entity.Property(e => e.Tokens).HasColumnName("tokens");
            entity.Property(e => e.Amount).HasColumnName("amount").HasColumnType("numeric(12,2)");
            entity.Property(e => e.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
            entity.Property(e => e.PaymentStatus).HasColumnName("payment_status").IsRequired();
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.HasIndex(e => new { e.AgentId, e.CreatedAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_agent_purchases_agent_created");

            entity.HasOne(e => e.Agent)
                .WithMany()
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("fk_agent_purchase_agent")
                .OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_agent_purchase_user")
                .OnDelete(DeleteBehavior.ClientSetNull);

            // Feature 032: pagamento pelo provedor de pagamentos. Do cartao, so a bandeira e o final.
            entity.Property(e => e.PaymentMethod).HasColumnName("payment_method");
            entity.Property(e => e.GatewayPaymentId).HasColumnName("gateway_payment_id").HasMaxLength(40);
            entity.Property(e => e.AgentSubscriptionId).HasColumnName("agent_subscription_id");
            entity.Property(e => e.DueDate).HasColumnName("due_date").HasColumnType("date");
            entity.Property(e => e.PaidAt).HasColumnName("paid_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.CardBrand).HasColumnName("card_brand").HasMaxLength(20);
            entity.Property(e => e.CardLast4).HasColumnName("card_last4").HasMaxLength(4);
            entity.Property(e => e.StatusCheckedAt).HasColumnName("status_checked_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.AppliedAt).HasColumnName("applied_at").HasColumnType("timestamp without time zone");
            entity.HasIndex(e => e.GatewayPaymentId)
                .IsUnique()
                .HasDatabaseName("ux_agent_purchases_gateway_payment")
                .HasFilter("gateway_payment_id IS NOT NULL");
            entity.HasIndex(e => e.AgentSubscriptionId).HasDatabaseName("ix_agent_purchases_subscription");
            // Feature 034: compra paga com o cartao salvo.
            entity.Property(e => e.PaidWithSavedCard).HasColumnName("paid_with_saved_card").IsRequired();
            // Feature 034 (research R10): a compra salvou o cartao (apagado se ela fechar sem pagamento).
            entity.Property(e => e.SavedCardOnPurchase).HasColumnName("saved_card_on_purchase").IsRequired();
            // Feature 035: preco cheio e credito do upgrade; aplicacao adiada da renovacao com downgrade paga antes.
            entity.Property(e => e.ListAmount).HasColumnName("list_amount").HasColumnType("numeric(12,2)");
            entity.Property(e => e.ProrationCredit).HasColumnName("proration_credit").HasColumnType("numeric(12,2)");
            entity.Property(e => e.ApplyAt).HasColumnName("apply_at").HasColumnType("timestamp without time zone");
            entity.Ignore(e => e.IsAwaitingApply);
            entity.HasIndex(e => e.ApplyAt)
                .HasDatabaseName("ix_agent_purchases_apply_at")
                .HasFilter("applied_at IS NULL AND apply_at IS NOT NULL");

            entity.HasOne(e => e.Subscription)
                .WithMany()
                .HasForeignKey(e => e.AgentSubscriptionId)
                .HasConstraintName("fk_agent_purchase_subscription")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // AgentSubscription (feature 032): assinatura recorrente do plano no provedor de pagamentos.
        modelBuilder.Entity<AgentSubscription>(entity =>
        {
            entity.ToTable("avabot_agent_subscriptions");
            entity.HasKey(e => e.AgentSubscriptionId).HasName("avabot_agent_subscriptions_pkey");
            entity.Property(e => e.AgentSubscriptionId).HasColumnName("agent_subscription_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.Property(e => e.GatewaySubscriptionId).HasColumnName("gateway_subscription_id").HasMaxLength(40);
            entity.Property(e => e.PlanKey).HasColumnName("plan_key").HasMaxLength(40).IsRequired();
            entity.Property(e => e.BillingCycle).HasColumnName("billing_cycle").IsRequired();
            entity.Property(e => e.Value).HasColumnName("value").HasColumnType("numeric(12,2)").IsRequired();
            entity.Property(e => e.PaymentMethod).HasColumnName("payment_method").IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").HasDefaultValue(AgentSubscriptionStatus.Pending).IsRequired();
            entity.Property(e => e.ScheduledPlanKey).HasColumnName("scheduled_plan_key").HasMaxLength(40);
            entity.Property(e => e.ScheduledBillingCycle).HasColumnName("scheduled_billing_cycle");
            entity.Property(e => e.CardBrand).HasColumnName("card_brand").HasMaxLength(20);
            entity.Property(e => e.CardLast4).HasColumnName("card_last4").HasMaxLength(4);
            entity.Property(e => e.NextDueDate).HasColumnName("next_due_date").HasColumnType("date");
            entity.Property(e => e.OverdueSince).HasColumnName("overdue_since").HasColumnType("date");
            entity.Property(e => e.OverdueNotices).HasColumnName("overdue_notices").HasDefaultValue(0).IsRequired();
            entity.Property(e => e.EndsAt).HasColumnName("ends_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.CanceledAt).HasColumnName("canceled_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp without time zone").IsRequired();

            entity.HasIndex(e => new { e.AgentId, e.Status }).HasDatabaseName("ix_agent_subscriptions_agent");
            entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("ix_agent_subscriptions_created_by");
            // No maximo uma assinatura ativa ou em atraso por agente.
            entity.HasIndex(e => e.AgentId)
                .IsUnique()
                .HasDatabaseName("ux_agent_subscriptions_agent_active")
                .HasFilter("status IN (2,3)");
            entity.HasIndex(e => e.GatewaySubscriptionId)
                .IsUnique()
                .HasDatabaseName("ux_agent_subscriptions_gateway")
                .HasFilter("gateway_subscription_id IS NOT NULL");

            entity.HasOne(e => e.Agent)
                .WithMany()
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("fk_agent_subscription_agent")
                .OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.CreatedBy)
                .WithMany()
                .HasForeignKey(e => e.CreatedByUserId)
                .HasConstraintName("fk_agent_subscription_user")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // AgentTokenLot (feature 033): lotes de tokens com validade (plano e pacotes comprados).
        modelBuilder.Entity<AgentTokenLot>(entity =>
        {
            entity.ToTable("avabot_agent_token_lots");
            entity.HasKey(e => e.LotId).HasName("avabot_agent_token_lots_pkey");
            entity.Property(e => e.LotId).HasColumnName("lot_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.Property(e => e.Source).HasColumnName("source").IsRequired();
            entity.Property(e => e.AgentPurchaseId).HasColumnName("agent_purchase_id");
            entity.Property(e => e.PlanKey).HasColumnName("plan_key").HasMaxLength(40);
            entity.Property(e => e.PlanName).HasColumnName("plan_name").HasMaxLength(80);
            entity.Property(e => e.TokensGranted).HasColumnName("tokens_granted").IsRequired();
            entity.Property(e => e.TokensUsed).HasColumnName("tokens_used").HasDefaultValue(0L).IsRequired();
            entity.Property(e => e.StartsAt).HasColumnName("starts_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.RevokedAt).HasColumnName("revoked_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.RevokeReason).HasColumnName("revoke_reason");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Ignore(e => e.Unused);

            entity.HasIndex(e => new { e.AgentId, e.ExpiresAt }).HasDatabaseName("ix_agent_token_lots_agent_expires");
            entity.HasIndex(e => new { e.AgentId, e.StartsAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_agent_token_lots_agent_starts");
            // A mesma confirmacao aplicada duas vezes nao duplica lotes (AddRangeAsync ignora o conflito).
            entity.HasIndex(e => new { e.AgentPurchaseId, e.StartsAt })
                .IsUnique()
                .HasDatabaseName("ux_agent_token_lots_purchase_start")
                .HasFilter("agent_purchase_id IS NOT NULL");

            entity.HasOne(e => e.Agent)
                .WithMany(a => a.TokenLots)
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("fk_agent_token_lot")
                .OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.Purchase)
                .WithMany()
                .HasForeignKey(e => e.AgentPurchaseId)
                .HasConstraintName("fk_agent_purchase_token_lot")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // PaymentEvent (feature 032): avisos do provedor de pagamentos ja recebidos (idempotencia). O corpo nao e gravado.
        modelBuilder.Entity<PaymentEvent>(entity =>
        {
            entity.ToTable("avabot_payment_events");
            entity.HasKey(e => e.PaymentEventId).HasName("avabot_payment_events_pkey");
            entity.Property(e => e.PaymentEventId).HasColumnName("payment_event_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.GatewayEventId).HasColumnName("gateway_event_id").HasMaxLength(60).IsRequired();
            entity.Property(e => e.Event).HasColumnName("event").HasMaxLength(60).IsRequired();
            entity.Property(e => e.GatewayPaymentId).HasColumnName("gateway_payment_id").HasMaxLength(40);
            entity.Property(e => e.Outcome).HasColumnName("outcome").HasMaxLength(40).IsRequired();
            entity.Property(e => e.ReceivedAt).HasColumnName("received_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.HasIndex(e => e.GatewayEventId).IsUnique().HasDatabaseName("ux_payment_events_event");
        });

        // AgentImage (feature 028): imagem do agente, uma por agente.
        modelBuilder.Entity<AgentImage>(entity =>
        {
            entity.ToTable("avabot_agent_images");
            entity.HasKey(e => e.AgentId).HasName("avabot_agent_images_pkey");
            entity.Property(e => e.AgentId).HasColumnName("agent_id").ValueGeneratedNever();
            entity.Property(e => e.Content).HasColumnName("content").HasColumnType("bytea").IsRequired();
            entity.Property(e => e.ContentType).HasColumnName("content_type").HasMaxLength(40).IsRequired();
            entity.Property(e => e.SizeBytes).HasColumnName("size_bytes").IsRequired();
            entity.Property(e => e.Sha256).HasColumnName("sha256").HasMaxLength(64).IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp without time zone").IsRequired();

            entity.HasOne(e => e.Agent)
                .WithOne(a => a.Image)
                .HasForeignKey<AgentImage>(e => e.AgentId)
                .HasConstraintName("fk_agent_image")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // AgentMember (feature 023): usuarios com acesso total ao agente.
        modelBuilder.Entity<AgentMember>(entity =>
        {
            entity.ToTable("avabot_agent_members");
            entity.HasKey(e => new { e.AgentId, e.UserId }).HasName("avabot_agent_members_pkey");
            entity.Property(e => e.AgentId).HasColumnName("agent_id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.InvitedByUserId).HasColumnName("invited_by_user_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.HasIndex(e => e.UserId).HasDatabaseName("ix_avabot_agent_members_user_id");

            entity.HasOne(e => e.Agent)
                .WithMany(a => a.Members)
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_agent_members")
                .OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .HasConstraintName("avabot_fk_users_agent_members")
                .OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.InvitedBy)
                .WithMany()
                .HasForeignKey(e => e.InvitedByUserId)
                .HasConstraintName("avabot_fk_inviters_agent_members")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // PasswordReset (feature 025): link de recuperacao de senha, so o hash do token.
        modelBuilder.Entity<PasswordReset>(entity =>
        {
            entity.ToTable("avabot_password_resets");
            entity.HasKey(e => e.PasswordResetId).HasName("avabot_password_resets_pkey");
            entity.Property(e => e.PasswordResetId).HasColumnName("password_reset_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(e => e.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").HasDefaultValue(PasswordResetStatus.Pending).IsRequired();
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.UsedAt).HasColumnName("used_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.HasIndex(e => e.TokenHash).IsUnique().HasDatabaseName("ix_avabot_password_resets_token_hash");
            entity.HasIndex(e => new { e.UserId, e.CreatedAt }).HasDatabaseName("ix_avabot_password_resets_user_id_created_at");

            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_user_password_reset")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // EmailVerificationCode (feature 036): codigo de confirmacao do e-mail, so o hash.
        modelBuilder.Entity<EmailVerificationCode>(entity =>
        {
            entity.ToTable("avabot_email_verification_codes");
            entity.HasKey(e => e.EmailVerificationCodeId).HasName("avabot_email_verification_codes_pkey");
            entity.Property(e => e.EmailVerificationCodeId).HasColumnName("email_verification_code_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(e => e.Email).HasColumnName("email").HasMaxLength(260).IsRequired();
            entity.Property(e => e.CodeHash).HasColumnName("code_hash").HasMaxLength(64).IsRequired();
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.Attempts).HasColumnName("attempts").HasDefaultValue(0).IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.UsedAt).HasColumnName("used_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.InvalidatedAt).HasColumnName("invalidated_at").HasColumnType("timestamp without time zone");
            entity.Ignore(e => e.AttemptsLeft);
            entity.HasIndex(e => new { e.UserId, e.CreatedAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_email_verification_codes_user_created");

            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_user_email_verification_code")
                .OnDelete(DeleteBehavior.Cascade);
        });

        // UserSavedCard (feature 034): cartao salvo da conta, so o token do provedor de pagamentos cifrado, a bandeira e o final.
        modelBuilder.Entity<UserSavedCard>(entity =>
        {
            entity.ToTable("avabot_user_saved_cards");
            entity.HasKey(e => e.SavedCardId).HasName("avabot_user_saved_cards_pkey");
            entity.Property(e => e.SavedCardId).HasColumnName("saved_card_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(e => e.GatewayCustomerId).HasColumnName("gateway_customer_id").HasMaxLength(40).IsRequired();
            entity.Property(e => e.TokenEncrypted).HasColumnName("token_encrypted").HasMaxLength(600).IsRequired();
            entity.Property(e => e.Brand).HasColumnName("brand").HasMaxLength(30).IsRequired();
            entity.Property(e => e.Last4).HasColumnName("last4").HasMaxLength(4).IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.HasIndex(e => e.UserId).IsUnique().HasDatabaseName("ux_user_saved_cards_user");

            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_user_saved_card")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // AgentInvite (feature 023): convite por link para virar membro.
        modelBuilder.Entity<AgentInvite>(entity =>
        {
            entity.ToTable("avabot_agent_invites");
            entity.HasKey(e => e.AgentInviteId).HasName("avabot_agent_invites_pkey");
            entity.Property(e => e.AgentInviteId).HasColumnName("agent_invite_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.Property(e => e.Email).HasColumnName("email").HasMaxLength(260).IsRequired();
            entity.Property(e => e.InvitedByUserId).HasColumnName("invited_by_user_id").IsRequired();
            entity.Property(e => e.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
            entity.Property(e => e.TokenEncrypted).HasColumnName("token_encrypted").HasMaxLength(512);
            entity.Property(e => e.Status).HasColumnName("status").HasDefaultValue(AgentInviteStatus.Pending).IsRequired();
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.AcceptedByUserId).HasColumnName("accepted_by_user_id");
            entity.Property(e => e.AcceptedAt).HasColumnName("accepted_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.HasIndex(e => e.TokenHash).IsUnique().HasDatabaseName("avabot_agent_invites_token_hash_key");
            entity.HasIndex(e => new { e.AgentId, e.Email })
                .IsUnique()
                .HasDatabaseName("ix_avabot_agent_invites_pending_email")
                .HasFilter("status = 1");

            entity.HasOne(e => e.Agent)
                .WithMany()
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_agent_invites")
                .OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.InvitedBy)
                .WithMany()
                .HasForeignKey(e => e.InvitedByUserId)
                .HasConstraintName("avabot_fk_inviters_agent_invites")
                .OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.AcceptedBy)
                .WithMany()
                .HasForeignKey(e => e.AcceptedByUserId)
                .HasConstraintName("avabot_fk_accepters_agent_invites")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // KnowledgeFile
        modelBuilder.Entity<KnowledgeFile>(entity =>
        {
            entity.ToTable("avabot_knowledge_files");
            entity.HasKey(e => e.KnowledgeFileId).HasName("avabot_knowledge_files_pkey");
            entity.Property(e => e.KnowledgeFileId).HasColumnName("knowledge_file_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id");
            entity.Property(e => e.FileName).HasColumnName("file_name").HasMaxLength(500).IsRequired();
            entity.Property(e => e.FileContent).HasColumnName("file_content").HasColumnType("text").IsRequired();
            entity.Property(e => e.FileSize).HasColumnName("file_size").IsRequired();
            entity.Property(e => e.ProcessingStatus).HasColumnName("processing_status").HasDefaultValue(ProcessingStatus.Processing).IsRequired();
            entity.Property(e => e.ErrorMessage).HasColumnName("error_message").HasColumnType("text");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp without time zone").IsRequired();

            entity.HasOne(e => e.Agent)
                .WithMany(a => a.KnowledgeFiles)
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_knowledge_files")
                .OnDelete(DeleteBehavior.Cascade);
        });

        // KnowledgeChunk (feature 021): trechos dos arquivos e busca textual, no lugar do Elasticsearch.
        // search_content = content normalizado na aplicacao (minusculas, sem acento), para nao depender
        // da extensao unaccent; search_vector e gerado pelo banco a partir dele.
        modelBuilder.Entity<KnowledgeChunk>(entity =>
        {
            entity.ToTable("avabot_knowledge_chunks");
            entity.HasKey(e => e.KnowledgeChunkId).HasName("avabot_knowledge_chunks_pkey");
            entity.Property(e => e.KnowledgeChunkId).HasColumnName("knowledge_chunk_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.Property(e => e.KnowledgeFileId).HasColumnName("knowledge_file_id").IsRequired();
            entity.Property(e => e.ChunkIndex).HasColumnName("chunk_index").IsRequired();
            entity.Property(e => e.Content).HasColumnName("content").HasColumnType("text").IsRequired();
            entity.Property(e => e.Embedding).HasColumnName("embedding").HasColumnType("real[]").IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property<string>(SearchContentProperty).HasColumnName("search_content").HasColumnType("text").IsRequired();
            entity.Property<NpgsqlTsVector>(SearchVectorProperty)
                .HasColumnName("search_vector")
                .HasColumnType("tsvector")
                .HasComputedColumnSql("to_tsvector('portuguese'::regconfig, search_content)", stored: true);

            entity.HasIndex(e => e.AgentId).HasDatabaseName("ix_avabot_knowledge_chunks_agent_id");
            entity.HasIndex(e => new { e.KnowledgeFileId, e.ChunkIndex }).IsUnique().HasDatabaseName("ix_avabot_knowledge_chunks_file_chunk");
            entity.HasIndex(SearchVectorProperty).HasMethod("GIN").HasDatabaseName("ix_avabot_knowledge_chunks_search_vector");

            // Cascade como os demais filhos do agente: trecho orfao apareceria na busca.
            entity.HasOne<Agent>()
                .WithMany()
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_knowledge_chunks")
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<KnowledgeFile>()
                .WithMany()
                .HasForeignKey(e => e.KnowledgeFileId)
                .HasConstraintName("avabot_fk_knowledge_files_knowledge_chunks")
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ChatSession
        modelBuilder.Entity<ChatSession>(entity =>
        {
            entity.ToTable("avabot_chat_sessions");
            entity.HasKey(e => e.ChatSessionId).HasName("avabot_chat_sessions_pkey");
            entity.Property(e => e.ChatSessionId).HasColumnName("chat_session_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id");
            entity.Property(e => e.UserName).HasColumnName("user_name").HasMaxLength(260);
            entity.Property(e => e.UserEmail).HasColumnName("user_email").HasMaxLength(260);
            entity.Property(e => e.UserPhone).HasColumnName("user_phone").HasMaxLength(50);
            entity.Property(e => e.StartedAt).HasColumnName("started_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.ResumeToken).HasColumnName("resume_token").HasMaxLength(32).IsRequired();
            entity.HasIndex(e => e.ResumeToken).IsUnique().HasDatabaseName("ix_avabot_chat_sessions_resume_token");
            entity.Property(e => e.EndedAt).HasColumnName("ended_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.Channel).HasColumnName("channel");
            // Feature 029: pessoa logada da conversa do painel.
            entity.Property(e => e.PanelUserId).HasColumnName("panel_user_id");
            // Feature 040: origem da sessao publica do site.
            entity.Property(e => e.ClientIp).HasColumnName("client_ip").HasMaxLength(45);
            entity.Property(e => e.UserAgent).HasColumnName("user_agent").HasMaxLength(300);
            entity.Property(e => e.OriginSite).HasColumnName("origin_site").HasMaxLength(200);

            entity.HasOne(e => e.PanelUser)
                .WithMany()
                .HasForeignKey(e => e.PanelUserId)
                .HasConstraintName("fk_chat_session_panel_user")
                .OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasOne(e => e.Agent)
                .WithMany(a => a.ChatSessions)
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_chat_sessions")
                .OnDelete(DeleteBehavior.Cascade);
        });

        // AgentTokenBalance (feature 027): saldo mensal de tokens por agente.
        modelBuilder.Entity<AgentTokenBalance>(entity =>
        {
            entity.ToTable("avabot_agent_token_balances");
            entity.HasKey(e => new { e.AgentId, e.PeriodStart }).HasName("avabot_agent_token_balances_pkey");
            entity.Property(e => e.AgentId).HasColumnName("agent_id");
            entity.Property(e => e.PeriodStart).HasColumnName("period_start").HasColumnType("date");
            entity.Property(e => e.QuotaTokens).HasColumnName("quota_tokens").IsRequired();
            entity.Property(e => e.UsedTokens).HasColumnName("used_tokens").HasDefaultValue(0L).IsRequired();
            entity.Property(e => e.BlockedMessages).HasColumnName("blocked_messages").HasDefaultValue(0).IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp without time zone").IsRequired();

            entity.HasOne(e => e.Agent)
                .WithMany(a => a.TokenBalances)
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_token_balances")
                .OnDelete(DeleteBehavior.Cascade);
        });

        // AgentDailyUsage (feature 040): consumo publico do dia (teto diario) e e-mails enviados ao dono.
        modelBuilder.Entity<AgentDailyUsage>(entity =>
        {
            entity.ToTable("avabot_agent_daily_usage");
            entity.HasKey(e => new { e.AgentId, e.Day }).HasName("avabot_agent_daily_usage_pkey");
            entity.Property(e => e.AgentId).HasColumnName("agent_id");
            entity.Property(e => e.Day).HasColumnName("day").HasColumnType("date");
            entity.Property(e => e.PublicTokens).HasColumnName("public_tokens").HasDefaultValue(0L).IsRequired();
            entity.Property(e => e.LowBalanceNotifiedAt).HasColumnName("low_balance_notified_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.ExhaustedNotifiedAt).HasColumnName("exhausted_notified_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.DailyCapNotifiedAt).HasColumnName("daily_cap_notified_at").HasColumnType("timestamp without time zone");

            entity.HasOne(e => e.Agent)
                .WithMany()
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_daily_usage")
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ChatBlock (feature 040): perguntas e conexoes recusadas por dia, canal e motivo.
        modelBuilder.Entity<ChatBlock>(entity =>
        {
            entity.ToTable("avabot_chat_blocks");
            entity.HasKey(e => new { e.AgentId, e.Day, e.Channel, e.Reason }).HasName("avabot_chat_blocks_pkey");
            entity.Property(e => e.AgentId).HasColumnName("agent_id");
            entity.Property(e => e.Day).HasColumnName("day").HasColumnType("date");
            entity.Property(e => e.Channel).HasColumnName("channel");
            entity.Property(e => e.Reason).HasColumnName("reason").HasMaxLength(30);
            entity.Property(e => e.BlockedCount).HasColumnName("blocked_count").HasDefaultValue(0).IsRequired();

            entity.HasOne(e => e.Agent)
                .WithMany()
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_chat_blocks")
                .OnDelete(DeleteBehavior.Cascade);
        });

        // AgentSecurityChange (feature 041)
        modelBuilder.Entity<AgentSecurityChange>(entity =>
        {
            entity.ToTable("avabot_agent_security_changes");
            entity.HasKey(e => e.SecurityChangeId).HasName("avabot_agent_security_changes_pkey");
            entity.Property(e => e.SecurityChangeId).HasColumnName("security_change_id");
            entity.Property(e => e.AgentId).HasColumnName("agent_id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.Setting).HasColumnName("setting").HasMaxLength(40).IsRequired();
            entity.Property(e => e.OldValue).HasColumnName("old_value");
            entity.Property(e => e.NewValue).HasColumnName("new_value");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone");
            entity.HasIndex(e => new { e.AgentId, e.CreatedAt }).HasDatabaseName("ix_avabot_agent_security_changes_agent_created");

            entity.HasOne(e => e.Agent)
                .WithMany()
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_security_changes")
                .OnDelete(DeleteBehavior.Cascade);
        });

        // TelegramChat
        modelBuilder.Entity<TelegramChat>(entity =>
        {
            entity.ToTable("avabot_telegram_chats");
            entity.HasKey(e => e.TelegramChatId).HasName("avabot_telegram_chats_pkey");
            entity.Property(e => e.TelegramChatId).HasColumnName("telegram_chat_id").ValueGeneratedNever();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.Property(e => e.ChatSessionId).HasColumnName("chat_session_id").IsRequired();
            entity.Property(e => e.TelegramUsername).HasColumnName("telegram_username").HasMaxLength(260);
            entity.Property(e => e.TelegramFirstName).HasColumnName("telegram_first_name").HasMaxLength(260);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp without time zone").IsRequired();

            entity.HasOne(e => e.Agent)
                .WithMany()
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_telegram_chat_agent")
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.ChatSession)
                .WithMany()
                .HasForeignKey(e => e.ChatSessionId)
                .HasConstraintName("avabot_fk_telegram_chat_session")
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ChatMessage
        modelBuilder.Entity<ChatMessage>(entity =>
        {
            entity.ToTable("avabot_chat_messages");
            entity.HasKey(e => e.ChatMessageId).HasName("avabot_chat_messages_pkey");
            entity.Property(e => e.ChatMessageId).HasColumnName("chat_message_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.ChatSessionId).HasColumnName("chat_session_id");
            entity.Property(e => e.SenderType).HasColumnName("sender_type").IsRequired();
            entity.Property(e => e.Content).HasColumnName("content").HasColumnType("text").IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();

            entity.HasOne(e => e.ChatSession)
                .WithMany(s => s.ChatMessages)
                .HasForeignKey(e => e.ChatSessionId)
                .HasConstraintName("avabot_fk_chat_sessions_chat_messages")
                .OnDelete(DeleteBehavior.Cascade);
        });

        // AgentPowerBIConfig
        modelBuilder.Entity<AgentPowerBIConfig>(entity =>
        {
            entity.ToTable("avabot_agent_powerbi_configs");
            entity.HasKey(e => e.AgentPowerBIConfigId).HasName("avabot_agent_powerbi_configs_pkey");
            entity.Property(e => e.AgentPowerBIConfigId).HasColumnName("agent_powerbi_config_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.HasIndex(e => e.AgentId).IsUnique().HasDatabaseName("avabot_agent_powerbi_configs_agent_id_key");
            entity.Property(e => e.TenantId).HasColumnName("tenant_id").HasMaxLength(64).IsRequired();
            entity.Property(e => e.ClientId).HasColumnName("client_id").HasMaxLength(64).IsRequired();
            entity.Property(e => e.ClientSecretEncrypted).HasColumnName("client_secret_encrypted").HasMaxLength(1000).IsRequired();
            entity.Property(e => e.ClientSecretHint).HasColumnName("client_secret_hint").HasMaxLength(8).IsRequired();
            entity.Property(e => e.LastTestAt).HasColumnName("last_test_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.LastTestSuccess).HasColumnName("last_test_success");
            entity.Property(e => e.LastTestMessage).HasColumnName("last_test_message").HasMaxLength(2000);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp without time zone").IsRequired();

            entity.HasOne(e => e.Agent)
                .WithOne(a => a.PowerBIConfig)
                .HasForeignKey<AgentPowerBIConfig>(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_agent_powerbi_configs")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // PowerBIDataset
        modelBuilder.Entity<PowerBIDataset>(entity =>
        {
            entity.ToTable("avabot_powerbi_datasets");
            entity.HasKey(e => e.PowerBIDatasetId).HasName("avabot_powerbi_datasets_pkey");
            entity.Property(e => e.PowerBIDatasetId).HasColumnName("powerbi_dataset_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.Property(e => e.WorkspaceId).HasColumnName("workspace_id").HasMaxLength(64).IsRequired();
            entity.Property(e => e.DatasetId).HasColumnName("dataset_id").HasMaxLength(64).IsRequired();
            entity.HasIndex(e => new { e.AgentId, e.DatasetId }).IsUnique().HasDatabaseName("avabot_powerbi_datasets_agent_id_dataset_id_key");
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(120).IsRequired();
            entity.Property(e => e.Description).HasColumnName("description").HasMaxLength(1000);
            entity.Property(e => e.ToolKey).HasColumnName("tool_key").HasMaxLength(60).IsRequired();
            entity.HasIndex(e => new { e.AgentId, e.ToolKey }).IsUnique().HasDatabaseName("avabot_powerbi_datasets_agent_id_tool_key_key");
            entity.Property(e => e.SchemaJson).HasColumnName("schema_json").HasColumnType("jsonb");
            entity.Property(e => e.SchemaStatus).HasColumnName("schema_status").HasDefaultValue(PowerBISchemaStatus.NotGenerated).IsRequired();
            entity.Property(e => e.SchemaGeneratedAt).HasColumnName("schema_generated_at").HasColumnType("timestamp without time zone");
            entity.Property(e => e.SchemaError).HasColumnName("schema_error").HasMaxLength(2000);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp without time zone").IsRequired();

            entity.HasOne(e => e.Agent)
                .WithMany(a => a.PowerBIDatasets)
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_powerbi_datasets")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // AiUsageRecord (feature 026): consumo de cada consulta ao provedor de IA, so numeros.
        modelBuilder.Entity<AiUsageRecord>(entity =>
        {
            entity.ToTable("avabot_ai_usage");
            entity.HasKey(e => e.AiUsageId).HasName("avabot_ai_usage_pkey");
            entity.Property(e => e.AiUsageId).HasColumnName("ai_usage_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.Property(e => e.ChatSessionId).HasColumnName("chat_session_id");
            entity.Property(e => e.UsageType).HasColumnName("usage_type").IsRequired();
            entity.Property(e => e.Channel).HasColumnName("channel");
            entity.Property(e => e.AiMode).HasColumnName("ai_mode").HasDefaultValue(AiMode.Own).IsRequired();
            entity.Property(e => e.Provider).HasColumnName("provider").HasMaxLength(40).IsRequired();
            entity.Property(e => e.Model).HasColumnName("model").HasMaxLength(120).IsRequired();
            entity.Property(e => e.Operation).HasColumnName("operation").HasMaxLength(20).IsRequired();
            entity.Property(e => e.InputTokens).HasColumnName("input_tokens");
            entity.Property(e => e.OutputTokens).HasColumnName("output_tokens");
            entity.Property(e => e.CachedInputTokens).HasColumnName("cached_input_tokens");
            entity.Property(e => e.ReasoningTokens).HasColumnName("reasoning_tokens");
            entity.Property(e => e.DurationMs).HasColumnName("duration_ms").IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.HasIndex(e => new { e.AgentId, e.CreatedAt }).HasDatabaseName("ix_avabot_ai_usage_agent_created");
            entity.HasIndex(e => e.ChatSessionId).HasDatabaseName("ix_avabot_ai_usage_chat_session_id");

            entity.HasOne(e => e.Agent)
                .WithMany()
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_ai_usage")
                .OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasOne(e => e.ChatSession)
                .WithMany()
                .HasForeignKey(e => e.ChatSessionId)
                .HasConstraintName("avabot_fk_chat_sessions_ai_usage")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // PowerBIQueryLog
        modelBuilder.Entity<PowerBIQueryLog>(entity =>
        {
            entity.ToTable("avabot_powerbi_query_logs");
            entity.HasKey(e => e.PowerBIQueryLogId).HasName("avabot_powerbi_query_logs_pkey");
            entity.Property(e => e.PowerBIQueryLogId).HasColumnName("powerbi_query_log_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.AgentId).HasColumnName("agent_id").IsRequired();
            entity.Property(e => e.ChatSessionId).HasColumnName("chat_session_id");
            entity.Property(e => e.PowerBIDatasetId).HasColumnName("powerbi_dataset_id");
            entity.Property(e => e.DatasetName).HasColumnName("dataset_name").HasMaxLength(120);
            entity.Property(e => e.ToolName).HasColumnName("tool_name").HasMaxLength(60).IsRequired();
            entity.Property(e => e.UserQuestion).HasColumnName("user_question").HasColumnType("text");
            entity.Property(e => e.Query).HasColumnName("query").HasColumnType("text");
            entity.Property(e => e.DurationMs).HasColumnName("duration_ms").IsRequired();
            entity.Property(e => e.RowCount).HasColumnName("row_count");
            entity.Property(e => e.Truncated).HasColumnName("truncated").HasDefaultValue(false).IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").IsRequired();
            entity.Property(e => e.ErrorMessage).HasColumnName("error_message").HasColumnType("text");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").IsRequired();
            entity.HasIndex(e => new { e.AgentId, e.CreatedAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_avabot_powerbi_query_logs_agent_id_created_at");

            entity.HasOne(e => e.Agent)
                .WithMany()
                .HasForeignKey(e => e.AgentId)
                .HasConstraintName("avabot_fk_agents_powerbi_query_logs")
                .OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasOne(e => e.ChatSession)
                .WithMany()
                .HasForeignKey(e => e.ChatSessionId)
                .HasConstraintName("avabot_fk_chat_sessions_powerbi_query_logs")
                .OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasOne(e => e.PowerBIDataset)
                .WithMany()
                .HasForeignKey(e => e.PowerBIDatasetId)
                .HasConstraintName("avabot_fk_powerbi_datasets_powerbi_query_logs")
                .OnDelete(DeleteBehavior.ClientSetNull);
        });
    }
}
