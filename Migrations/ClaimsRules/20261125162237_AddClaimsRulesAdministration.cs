using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClaimsPortal.Migrations.ClaimsRules
{
    /// <inheritdoc />
    public partial class AddClaimsRulesAdministration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CoverageProgram",
                columns: table => new
                {
                    CoverageProgramId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProgramCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Jurisdiction = table.Column<string>(type: "nvarchar(2)", maxLength: 2, nullable: false),
                    VehicleUse = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsTlc = table.Column<bool>(type: "bit", nullable: false),
                    SupportsSplitLimits = table.Column<bool>(type: "bit", nullable: false),
                    SupportsCombinedSingleLimits = table.Column<bool>(type: "bit", nullable: false),
                    SupportsNyPip = table.Column<bool>(type: "bit", nullable: false),
                    SupportsTlcApip = table.Column<bool>(type: "bit", nullable: false),
                    SupportsObel = table.Column<bool>(type: "bit", nullable: false),
                    EffectiveDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpirationDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    CreatedDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ModifiedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    ModifiedDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ChangeReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ConcurrencyToken = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CoverageProgram", x => x.CoverageProgramId);
                    table.CheckConstraint("CK_CoverageProgram_Apip", "[SupportsTlcApip] = 0 OR ([SupportsNyPip] = 1 AND [IsTlc] = 1)");
                    table.CheckConstraint("CK_CoverageProgram_Dates", "[ExpirationDate] IS NULL OR [ExpirationDate] > [EffectiveDate]");
                    table.CheckConstraint("CK_CoverageProgram_Limits", "[SupportsSplitLimits] = 1 OR [SupportsCombinedSingleLimits] = 1");
                    table.CheckConstraint("CK_CoverageProgram_Obel", "[SupportsObel] = 0 OR [SupportsNyPip] = 1");
                    table.CheckConstraint("CK_CoverageProgram_Pip", "[SupportsNyPip] = 0 OR [Jurisdiction] = 'NY'");
                });

            migrationBuilder.CreateTable(
                name: "AutoFeatureRule",
                columns: table => new
                {
                    AutoFeatureRuleId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CoverageProgramId = table.Column<long>(type: "bigint", nullable: false),
                    RuleCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    PartyType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    InjuryFlag = table.Column<bool>(type: "bit", nullable: true),
                    PropertyDamageFlag = table.Column<bool>(type: "bit", nullable: true),
                    VehicleDamageFlag = table.Column<bool>(type: "bit", nullable: true),
                    Cause = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    FeatureType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    RuleVersion = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    EffectiveDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpirationDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    CreatedDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ModifiedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    ModifiedDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ChangeReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ConcurrencyToken = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AutoFeatureRule", x => x.AutoFeatureRuleId);
                    table.CheckConstraint("CK_AutoFeatureRule_Dates", "[ExpirationDate] IS NULL OR [ExpirationDate] > [EffectiveDate]");
                    table.CheckConstraint("CK_AutoFeatureRule_Version", "[RuleVersion] > 0 AND [Priority] >= 0 AND [Priority] <= 10000");
                    table.ForeignKey(
                        name: "FK_AutoFeatureRule_CoverageProgram_CoverageProgramId",
                        column: x => x.CoverageProgramId,
                        principalTable: "CoverageProgram",
                        principalColumn: "CoverageProgramId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CoverageProgramHistory",
                columns: table => new
                {
                    HistoryId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CoverageProgramId = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    CreatedDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ChangeReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    BeforeJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AfterJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CoverageProgramHistory", x => x.HistoryId);
                    table.ForeignKey(
                        name: "FK_CoverageProgramHistory_CoverageProgram_CoverageProgramId",
                        column: x => x.CoverageProgramId,
                        principalTable: "CoverageProgram",
                        principalColumn: "CoverageProgramId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AutoFeatureRuleHistory",
                columns: table => new
                {
                    HistoryId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AutoFeatureRuleId = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    CreatedDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ChangeReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    BeforeJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AfterJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AutoFeatureRuleHistory", x => x.HistoryId);
                    table.ForeignKey(
                        name: "FK_AutoFeatureRuleHistory_AutoFeatureRule_AutoFeatureRuleId",
                        column: x => x.AutoFeatureRuleId,
                        principalTable: "AutoFeatureRule",
                        principalColumn: "AutoFeatureRuleId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AutoFeatureRule_CoverageProgramId_RuleCode",
                table: "AutoFeatureRule",
                columns: new[] { "CoverageProgramId", "RuleCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AutoFeatureRuleHistory_AutoFeatureRuleId",
                table: "AutoFeatureRuleHistory",
                column: "AutoFeatureRuleId");

            migrationBuilder.CreateIndex(
                name: "IX_AutoFeatureRuleHistory_CreatedBy_OperationId",
                table: "AutoFeatureRuleHistory",
                columns: new[] { "CreatedBy", "OperationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CoverageProgram_ProgramCode",
                table: "CoverageProgram",
                column: "ProgramCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CoverageProgramHistory_CoverageProgramId",
                table: "CoverageProgramHistory",
                column: "CoverageProgramId");

            migrationBuilder.CreateIndex(
                name: "IX_CoverageProgramHistory_CreatedBy_OperationId",
                table: "CoverageProgramHistory",
                columns: new[] { "CreatedBy", "OperationId" },
                unique: true);

            InstallGuards(migrationBuilder, "CoverageProgram", "CoverageProgramId", "ProgramCode");
            InstallGuards(migrationBuilder, "AutoFeatureRule", "AutoFeatureRuleId", "RuleCode");
            migrationBuilder.Sql("ALTER TABLE [CoverageProgram] ADD CONSTRAINT [CK_CoverageProgram_Tlc] CHECK ([IsTlc]=0 OR [Jurisdiction]='NY');");
            migrationBuilder.Sql("""
                ALTER TABLE [AutoFeatureRule] ADD CONSTRAINT [CK_AutoFeatureRule_Predicates] CHECK (
                    (
                        ([PartyType] IN ('InsuredDriver','InsuredPassenger','Pedestrian','Bicyclist','ThirdPartyDriver','ThirdPartyPassenger')
                         AND ISNULL([InjuryFlag],0)=1 AND [PropertyDamageFlag] IS NULL AND [VehicleDamageFlag] IS NULL)
                        OR ([PartyType] IN ('ThirdPartyVehicle','InsuredVehicle')
                            AND ISNULL([VehicleDamageFlag],0)=1 AND [InjuryFlag] IS NULL AND [PropertyDamageFlag] IS NULL)
                        OR ([PartyType] IN ('PedestrianProperty','BicyclistProperty','OtherProperty')
                            AND ISNULL([PropertyDamageFlag],0)=1 AND [InjuryFlag] IS NULL AND [VehicleDamageFlag] IS NULL)
                    ) AND (
                        ([PartyType]='InsuredDriver' AND [FeatureType]='PIP')
                        OR ([PartyType] IN ('InsuredPassenger','Pedestrian','Bicyclist') AND [FeatureType] IN ('PIP','BI'))
                        OR ([PartyType] IN ('ThirdPartyDriver','ThirdPartyPassenger') AND [FeatureType]='BI')
                        OR ([PartyType] IN ('PedestrianProperty','BicyclistProperty','OtherProperty','ThirdPartyVehicle') AND [FeatureType]='PD')
                        OR ([PartyType]='InsuredVehicle' AND [FeatureType] IN ('Collision','Comprehensive'))
                    ) AND (
                        ([PartyType]<>'InsuredVehicle' AND [Cause] IS NULL)
                        OR ([PartyType]='InsuredVehicle' AND [Cause] IS NOT NULL AND (
                            ([FeatureType]='Collision' AND [Cause]='Collision')
                            OR ([FeatureType]='Comprehensive' AND [Cause] IN ('Fire','Theft','Flood','Vandalism','Glass','Animal','OtherNonCollision'))
                        ))
                    )
                );
                """);
        }

        private static void InstallGuards(MigrationBuilder migrationBuilder, string table, string key, string code)
        {
            migrationBuilder.Sql($"""
                ALTER TABLE [{table}] ADD CONSTRAINT [CK_{table}_Code] CHECK (
                    LEN([{code}]) BETWEEN 2 AND 50
                    AND [{code}] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^A-Z0-9_]%'
                    AND LEFT([{code}],1) COLLATE Latin1_General_100_BIN2 LIKE '[A-Z]'
                );
                """);
            var identityGuard = table == "CoverageProgram"
                ? "i.[Jurisdiction]<>d.[Jurisdiction] OR i.[VehicleUse]<>d.[VehicleUse] OR i.[IsTlc]<>d.[IsTlc] OR i.[EffectiveDate]<>d.[EffectiveDate]"
                : "i.[CoverageProgramId]<>d.[CoverageProgramId] OR i.[RuleVersion]<>d.[RuleVersion]+1";
            var insertGuard = table == "AutoFeatureRule" ? " OR i.[RuleVersion]<>1" : "";
            var capabilityGuard = table == "AutoFeatureRule"
                ? """
                    IF EXISTS (SELECT 1 FROM inserted i JOIN [CoverageProgram] p ON p.[CoverageProgramId]=i.[CoverageProgramId]
                               WHERE i.[FeatureType]='PIP' AND p.[SupportsNyPip]=0)
                        THROW 51000, 'Program does not support NY PIP.', 1;
                    """
                : """
                    IF EXISTS (SELECT 1 FROM inserted i JOIN [AutoFeatureRule] r ON r.[CoverageProgramId]=i.[CoverageProgramId]
                               WHERE i.[SupportsNyPip]=0 AND r.[FeatureType]='PIP' AND r.[IsActive]=1
                               AND (r.[ExpirationDate] IS NULL OR r.[ExpirationDate]>SYSDATETIMEOFFSET()))
                        THROW 51000, 'Expire or disable PIP rules before removing PIP support.', 1;
                    """;
            migrationBuilder.Sql($"""
                CREATE TRIGGER [TR_{table}_Audit] ON [{table}] AFTER INSERT, UPDATE, DELETE AS
                BEGIN
                    SET NOCOUNT ON;
                    IF EXISTS (SELECT 1 FROM deleted) AND NOT EXISTS (SELECT 1 FROM inserted)
                        THROW 51000, 'Physical deletion of Claims Rules records is prohibited.', 1;
                    IF NOT EXISTS (SELECT 1 FROM inserted) RETURN;
                    IF (SELECT COUNT(*) FROM inserted)<>1
                        THROW 51000, 'One audited rule mutation is required per operation.', 1;
                    DECLARE @actor nvarchar(256)=CONVERT(nvarchar(256),SESSION_CONTEXT(N'ClaimsRulesActor'));
                    DECLARE @action nvarchar(30)=CONVERT(nvarchar(30),SESSION_CONTEXT(N'ClaimsRulesAction'));
                    DECLARE @operation uniqueidentifier=TRY_CONVERT(uniqueidentifier,CONVERT(nvarchar(36),SESSION_CONTEXT(N'ClaimsRulesOperation')));
                    DECLARE @hash nvarchar(64)=CONVERT(nvarchar(64),SESSION_CONTEXT(N'ClaimsRulesHash'));
                    IF @actor IS NULL OR LEN(LTRIM(RTRIM(@actor)))=0 OR @operation IS NULL
                        OR @operation='00000000-0000-0000-0000-000000000000' OR @hash IS NULL OR LEN(@hash)<>64
                        OR @action IS NULL OR @action NOT IN ('Create','Edit','Expire')
                        THROW 51000, 'Trusted mutation context is required.', 1;
                    IF (EXISTS (SELECT 1 FROM deleted) AND @action='Create')
                        OR (NOT EXISTS (SELECT 1 FROM deleted) AND @action<>'Create')
                        THROW 51000, 'Mutation action does not match the write.', 1;
                    IF EXISTS (SELECT 1 FROM inserted i WHERE i.[ModifiedBy]<>@actor
                               OR LEN(LTRIM(RTRIM(i.[ChangeReason])))=0 OR i.[ModifiedDate]<i.[CreatedDate])
                        THROW 51000, 'Invalid audit attribution.', 1;
                    IF NOT EXISTS (SELECT 1 FROM deleted) AND EXISTS
                        (SELECT 1 FROM inserted i WHERE i.[CreatedBy]<>@actor OR i.[CreatedDate]<>i.[ModifiedDate]{insertGuard})
                        THROW 51000, 'Invalid creation attribution.', 1;
                    IF EXISTS (SELECT 1 FROM inserted i JOIN deleted d ON i.[{key}]=d.[{key}]
                               WHERE i.[CreatedBy]<>d.[CreatedBy] OR i.[CreatedDate]<>d.[CreatedDate]
                               OR i.[{code}]<>d.[{code}] OR i.[ConcurrencyToken]=d.[ConcurrencyToken] OR {identityGuard})
                        THROW 51000, 'Identity, creation audit and version invariants are immutable.', 1;
                    {capabilityGuard}
                    INSERT INTO [{table}History] ([{key}],[Action],[OperationId],[RequestHash],[CreatedBy],[CreatedDate],[ChangeReason],[BeforeJson],[AfterJson])
                    SELECT i.[{key}],@action,@operation,@hash,@actor,i.[ModifiedDate],i.[ChangeReason],
                           CASE WHEN EXISTS (SELECT 1 FROM deleted d WHERE d.[{key}]=i.[{key}])
                                THEN (SELECT d.* FROM deleted d WHERE d.[{key}]=i.[{key}] FOR JSON PATH, INCLUDE_NULL_VALUES, WITHOUT_ARRAY_WRAPPER) END,
                           (SELECT a.* FROM inserted a WHERE a.[{key}]=i.[{key}] FOR JSON PATH, INCLUDE_NULL_VALUES, WITHOUT_ARRAY_WRAPPER)
                    FROM inserted i;
                END
                """);
            migrationBuilder.Sql($"""
                CREATE TRIGGER [TR_{table}History_Immutable] ON [{table}History] AFTER INSERT, UPDATE, DELETE AS
                BEGIN
                    SET NOCOUNT ON;
                    IF EXISTS (SELECT 1 FROM deleted)
                        OR TRIGGER_NESTLEVEL(OBJECT_ID(N'TR_{table}_Audit'),'AFTER','DML')<>1
                        THROW 51000, 'History is append-only and may only be generated by the audited writer.', 1;
                END
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new InvalidOperationException("Claims Rules rollback is non-destructive. Disable access and retain configuration/history.");
    }
}
