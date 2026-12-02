using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TurnBasedGame.IdentityService.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

        migrationBuilder.CreateTable(
            name: "asp_net_roles",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                normalized_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                concurrency_stamp = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asp_net_roles", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "asp_net_users",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                normalized_user_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                normalized_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                email_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                password_hash = table.Column<string>(type: "text", nullable: true),
                security_stamp = table.Column<string>(type: "text", nullable: true),
                concurrency_stamp = table.Column<string>(type: "text", nullable: true),
                phone_number = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                phone_number_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                two_factor_enabled = table.Column<bool>(type: "boolean", nullable: false),
                lockout_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                lockout_enabled = table.Column<bool>(type: "boolean", nullable: false),
                access_failed_count = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asp_net_users", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "data_protection_keys",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                friendly_name = table.Column<string>(type: "text", nullable: true),
                xml = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_data_protection_keys", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "inbox_state",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                message_id = table.Column<Guid>(type: "uuid", nullable: false),
                consumer_id = table.Column<Guid>(type: "uuid", nullable: false),
                lock_id = table.Column<Guid>(type: "uuid", nullable: false),
                row_version = table.Column<byte[]>(type: "bytea", rowVersion: true, nullable: true),
                received = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                receive_count = table.Column<int>(type: "integer", nullable: false),
                expiration_time = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                consumed = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                delivered = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                last_sequence_number = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_inbox_state", x => x.id);
                table.UniqueConstraint("ak_inbox_state_message_id_consumer_id", x => new { x.message_id, x.consumer_id });
            });

        migrationBuilder.CreateTable(
            name: "open_iddict_applications",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                application_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                client_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                client_secret = table.Column<string>(type: "text", nullable: true),
                client_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                concurrency_token = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                consent_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                display_name = table.Column<string>(type: "text", nullable: true),
                display_names = table.Column<string>(type: "text", nullable: true),
                json_web_key_set = table.Column<string>(type: "text", nullable: true),
                permissions = table.Column<string>(type: "text", nullable: true),
                post_logout_redirect_uris = table.Column<string>(type: "text", nullable: true),
                properties = table.Column<string>(type: "text", nullable: true),
                redirect_uris = table.Column<string>(type: "text", nullable: true),
                requirements = table.Column<string>(type: "text", nullable: true),
                settings = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_open_iddict_applications", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "open_iddict_scopes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                concurrency_token = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                description = table.Column<string>(type: "text", nullable: true),
                descriptions = table.Column<string>(type: "text", nullable: true),
                display_name = table.Column<string>(type: "text", nullable: true),
                display_names = table.Column<string>(type: "text", nullable: true),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                properties = table.Column<string>(type: "text", nullable: true),
                resources = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_open_iddict_scopes", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "outbox_state",
            columns: table => new
            {
                outbox_id = table.Column<Guid>(type: "uuid", nullable: false),
                lock_id = table.Column<Guid>(type: "uuid", nullable: false),
                row_version = table.Column<byte[]>(type: "bytea", rowVersion: true, nullable: true),
                created = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                delivered = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                last_sequence_number = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outbox_state", x => x.outbox_id);
            });

        migrationBuilder.CreateTable(
            name: "asp_net_role_claims",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                role_id = table.Column<Guid>(type: "uuid", nullable: false),
                claim_type = table.Column<string>(type: "text", nullable: true),
                claim_value = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asp_net_role_claims", x => x.id);
                table.ForeignKey(
                    name: "fk_asp_net_role_claims_asp_net_roles_role_id",
                    column: x => x.role_id,
                    principalTable: "asp_net_roles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "asp_net_user_claims",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                claim_type = table.Column<string>(type: "text", nullable: true),
                claim_value = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asp_net_user_claims", x => x.id);
                table.ForeignKey(
                    name: "fk_asp_net_user_claims_asp_net_users_user_id",
                    column: x => x.user_id,
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "asp_net_user_logins",
            columns: table => new
            {
                login_provider = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                provider_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                provider_display_name = table.Column<string>(type: "text", nullable: true),
                user_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asp_net_user_logins", x => new { x.login_provider, x.provider_key });
                table.ForeignKey(
                    name: "fk_asp_net_user_logins_asp_net_users_user_id",
                    column: x => x.user_id,
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "asp_net_user_passkeys",
            columns: table => new
            {
                credential_id = table.Column<byte[]>(type: "bytea", maxLength: 1024, nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                data = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asp_net_user_passkeys", x => x.credential_id);
                table.ForeignKey(
                    name: "fk_asp_net_user_passkeys_asp_net_users_user_id",
                    column: x => x.user_id,
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "asp_net_user_roles",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                role_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asp_net_user_roles", x => new { x.user_id, x.role_id });
                table.ForeignKey(
                    name: "fk_asp_net_user_roles_asp_net_roles_role_id",
                    column: x => x.role_id,
                    principalTable: "asp_net_roles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_asp_net_user_roles_asp_net_users_user_id",
                    column: x => x.user_id,
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "asp_net_user_tokens",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                login_provider = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                value = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asp_net_user_tokens", x => new { x.user_id, x.login_provider, x.name });
                table.ForeignKey(
                    name: "fk_asp_net_user_tokens_asp_net_users_user_id",
                    column: x => x.user_id,
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "email_change_reverts",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                previous_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                changed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                expires_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                used_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                kept_passkey_ids = table.Column<List<string>>(type: "text[]", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_email_change_reverts", x => x.id);
                table.ForeignKey(
                    name: "fk_email_change_reverts_asp_net_users_account_id",
                    column: x => x.account_id,
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "password_lockouts",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                network = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                failed_attempts = table.Column<int>(type: "integer", nullable: false),
                lockouts = table.Column<int>(type: "integer", nullable: false),
                locked_until_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                last_failure_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_password_lockouts", x => x.id);
                table.ForeignKey(
                    name: "fk_password_lockouts_asp_net_users_account_id",
                    column: x => x.account_id,
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "player_profiles",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                nickname = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                normalized_nickname = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "C"),
                display_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                avatar_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                registered_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                is_banned = table.Column<bool>(type: "boolean", nullable: false),
                ban_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                banned_by_admin_id = table.Column<Guid>(type: "uuid", nullable: true),
                banned_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                unbanned_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                is_admin = table.Column<bool>(type: "boolean", nullable: false),
                confirmation_email_requested_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                password_reset_email_requested_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                email_change_email_requested_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                address_attempt_email_requested_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                passkey_change_requested_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                passkey_change_request_id = table.Column<Guid>(type: "uuid", nullable: true),
                is_activated = table.Column<bool>(type: "boolean", nullable: false),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                deleted_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_player_profiles", x => x.id);
                table.ForeignKey(
                    name: "fk_player_profiles_asp_net_users_banned_by_admin_id",
                    column: x => x.banned_by_admin_id,
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_player_profiles_asp_net_users_id",
                    column: x => x.id,
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "open_iddict_authorizations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                application_id = table.Column<Guid>(type: "uuid", nullable: true),
                concurrency_token = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                creation_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                properties = table.Column<string>(type: "text", nullable: true),
                scopes = table.Column<string>(type: "text", nullable: true),
                status = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                subject = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_open_iddict_authorizations", x => x.id);
                table.ForeignKey(
                    name: "fk_open_iddict_authorizations_open_iddict_applications_applica",
                    column: x => x.application_id,
                    principalTable: "open_iddict_applications",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "outbox_message",
            columns: table => new
            {
                sequence_number = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                enqueue_time = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                sent_time = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                headers = table.Column<string>(type: "text", nullable: true),
                properties = table.Column<string>(type: "text", nullable: true),
                inbox_message_id = table.Column<Guid>(type: "uuid", nullable: true),
                inbox_consumer_id = table.Column<Guid>(type: "uuid", nullable: true),
                outbox_id = table.Column<Guid>(type: "uuid", nullable: true),
                message_id = table.Column<Guid>(type: "uuid", nullable: false),
                content_type = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                message_type = table.Column<string>(type: "text", nullable: false),
                body = table.Column<string>(type: "text", nullable: false),
                conversation_id = table.Column<Guid>(type: "uuid", nullable: true),
                correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                initiator_id = table.Column<Guid>(type: "uuid", nullable: true),
                request_id = table.Column<Guid>(type: "uuid", nullable: true),
                source_address = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                destination_address = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                response_address = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                fault_address = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                expiration_time = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outbox_message", x => x.sequence_number);
                table.ForeignKey(
                    name: "fk_outbox_message_inbox_state_inbox_message_id_inbox_consumer_",
                    columns: x => new { x.inbox_message_id, x.inbox_consumer_id },
                    principalTable: "inbox_state",
                    principalColumns: new[] { "message_id", "consumer_id" });
                table.ForeignKey(
                    name: "fk_outbox_message_outbox_state_outbox_id",
                    column: x => x.outbox_id,
                    principalTable: "outbox_state",
                    principalColumn: "outbox_id");
            });

        migrationBuilder.CreateTable(
            name: "passkey_sign_ins",
            columns: table => new
            {
                credential_id = table.Column<byte[]>(type: "bytea", maxLength: 1024, nullable: false),
                last_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_passkey_sign_ins", x => x.credential_id);
                table.ForeignKey(
                    name: "fk_passkey_sign_ins_asp_net_user_passkeys_credential_id",
                    column: x => x.credential_id,
                    principalTable: "asp_net_user_passkeys",
                    principalColumn: "credential_id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "open_iddict_tokens",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                application_id = table.Column<Guid>(type: "uuid", nullable: true),
                authorization_id = table.Column<Guid>(type: "uuid", nullable: true),
                concurrency_token = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                creation_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                expiration_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                payload = table.Column<string>(type: "text", nullable: true),
                properties = table.Column<string>(type: "text", nullable: true),
                redemption_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                reference_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                status = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                subject = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                type = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_open_iddict_tokens", x => x.id);
                table.ForeignKey(
                    name: "fk_open_iddict_tokens_open_iddict_applications_application_id",
                    column: x => x.application_id,
                    principalTable: "open_iddict_applications",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_open_iddict_tokens_open_iddict_authorizations_authorization",
                    column: x => x.authorization_id,
                    principalTable: "open_iddict_authorizations",
                    principalColumn: "id");
            });

        migrationBuilder.CreateIndex(
            name: "ix_asp_net_role_claims_role_id",
            table: "asp_net_role_claims",
            column: "role_id");

        migrationBuilder.CreateIndex(
            name: "ix_asp_net_roles_normalized_name",
            table: "asp_net_roles",
            column: "normalized_name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_asp_net_user_claims_user_id",
            table: "asp_net_user_claims",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_asp_net_user_logins_user_id",
            table: "asp_net_user_logins",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_asp_net_user_passkeys_user_id",
            table: "asp_net_user_passkeys",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_asp_net_user_roles_role_id",
            table: "asp_net_user_roles",
            column: "role_id");

        migrationBuilder.CreateIndex(
            name: "ix_asp_net_users_normalized_email",
            table: "asp_net_users",
            column: "normalized_email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_asp_net_users_normalized_email_trgm",
            table: "asp_net_users",
            column: "normalized_email")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_asp_net_users_normalized_user_name",
            table: "asp_net_users",
            column: "normalized_user_name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_email_change_reverts_account_changes",
            table: "email_change_reverts",
            columns: new[] { "account_id", "changed_at_utc" });

        migrationBuilder.CreateIndex(
            name: "ix_email_change_reverts_expiry",
            table: "email_change_reverts",
            column: "expires_at_utc");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_state_delivered",
            table: "inbox_state",
            column: "delivered");

        migrationBuilder.CreateIndex(
            name: "ix_open_iddict_applications_client_id",
            table: "open_iddict_applications",
            column: "client_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_open_iddict_authorizations_application_id_status_subject_ty",
            table: "open_iddict_authorizations",
            columns: new[] { "application_id", "status", "subject", "type" });

        migrationBuilder.CreateIndex(
            name: "ix_open_iddict_authorizations_creation_date",
            table: "open_iddict_authorizations",
            column: "creation_date");

        migrationBuilder.CreateIndex(
            name: "ix_open_iddict_scopes_name",
            table: "open_iddict_scopes",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_open_iddict_tokens_application_id_status_subject_type",
            table: "open_iddict_tokens",
            columns: new[] { "application_id", "status", "subject", "type" });

        migrationBuilder.CreateIndex(
            name: "ix_open_iddict_tokens_authorization_id",
            table: "open_iddict_tokens",
            column: "authorization_id");

        migrationBuilder.CreateIndex(
            name: "ix_open_iddict_tokens_creation_date",
            table: "open_iddict_tokens",
            column: "creation_date");

        migrationBuilder.CreateIndex(
            name: "ix_open_iddict_tokens_reference_id",
            table: "open_iddict_tokens",
            column: "reference_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_outbox_message_enqueue_time",
            table: "outbox_message",
            column: "enqueue_time");

        migrationBuilder.CreateIndex(
            name: "ix_outbox_message_expiration_time",
            table: "outbox_message",
            column: "expiration_time");

        migrationBuilder.CreateIndex(
            name: "ix_outbox_message_inbox_message_id_inbox_consumer_id_sequence_",
            table: "outbox_message",
            columns: new[] { "inbox_message_id", "inbox_consumer_id", "sequence_number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_outbox_message_outbox_id_sequence_number",
            table: "outbox_message",
            columns: new[] { "outbox_id", "sequence_number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_outbox_state_created",
            table: "outbox_state",
            column: "created");

        migrationBuilder.CreateIndex(
            name: "ix_password_lockouts_last_failure",
            table: "password_lockouts",
            column: "last_failure_at_utc");

        migrationBuilder.CreateIndex(
            name: "ix_password_lockouts_pair",
            table: "password_lockouts",
            columns: new[] { "account_id", "network" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_player_profiles_banned_by_admin_id",
            table: "player_profiles",
            column: "banned_by_admin_id");

        migrationBuilder.CreateIndex(
            name: "ix_player_profiles_display_name_trgm",
            table: "player_profiles",
            column: "display_name")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_player_profiles_nickname_trgm",
            table: "player_profiles",
            column: "nickname")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_player_profiles_normalized_nickname",
            table: "player_profiles",
            column: "normalized_nickname",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_player_profiles_picker",
            table: "player_profiles",
            columns: new[] { "normalized_nickname", "id" },
            filter: "is_activated AND NOT is_banned AND NOT is_deleted");

        migrationBuilder.CreateIndex(
            name: "ix_player_profiles_picker_display_name_trgm",
            table: "player_profiles",
            column: "display_name",
            filter: "is_activated AND NOT is_banned AND NOT is_deleted")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_player_profiles_picker_nickname_trgm",
            table: "player_profiles",
            column: "nickname",
            filter: "is_activated AND NOT is_banned AND NOT is_deleted")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_player_profiles_registered_at_utc_id",
            table: "player_profiles",
            columns: new[] { "registered_at_utc", "id" });

        migrationBuilder.CreateIndex(
            name: "ix_player_profiles_unconfirmed",
            table: "player_profiles",
            column: "registered_at_utc",
            filter: "NOT is_activated");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "asp_net_role_claims");

        migrationBuilder.DropTable(
            name: "asp_net_user_claims");

        migrationBuilder.DropTable(
            name: "asp_net_user_logins");

        migrationBuilder.DropTable(
            name: "asp_net_user_roles");

        migrationBuilder.DropTable(
            name: "asp_net_user_tokens");

        migrationBuilder.DropTable(
            name: "data_protection_keys");

        migrationBuilder.DropTable(
            name: "email_change_reverts");

        migrationBuilder.DropTable(
            name: "open_iddict_scopes");

        migrationBuilder.DropTable(
            name: "open_iddict_tokens");

        migrationBuilder.DropTable(
            name: "outbox_message");

        migrationBuilder.DropTable(
            name: "passkey_sign_ins");

        migrationBuilder.DropTable(
            name: "password_lockouts");

        migrationBuilder.DropTable(
            name: "player_profiles");

        migrationBuilder.DropTable(
            name: "asp_net_roles");

        migrationBuilder.DropTable(
            name: "open_iddict_authorizations");

        migrationBuilder.DropTable(
            name: "inbox_state");

        migrationBuilder.DropTable(
            name: "outbox_state");

        migrationBuilder.DropTable(
            name: "asp_net_user_passkeys");

        migrationBuilder.DropTable(
            name: "open_iddict_applications");

        migrationBuilder.DropTable(
            name: "asp_net_users");
    }
}
