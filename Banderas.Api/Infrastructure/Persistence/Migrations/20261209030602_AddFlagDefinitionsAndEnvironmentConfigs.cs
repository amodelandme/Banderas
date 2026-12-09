using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Banderas.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFlagDefinitionsAndEnvironmentConfigs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "flag_definitions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Tags = table.Column<string>(type: "jsonb", nullable: false),
                    Variations = table.Column<string>(type: "jsonb", nullable: false),
                    Salt = table.Column<string>(type: "character(32)", fixedLength: true, maxLength: 32, nullable: false),
                    IsArchived = table.Column<bool>(type: "boolean", nullable: false),
                    ArchivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_flag_definitions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_flag_definitions_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "environment_configs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FlagDefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    EnvironmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsOn = table.Column<bool>(type: "boolean", nullable: false),
                    OffVariation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Rollout = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_environment_configs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_environment_configs_environments_EnvironmentId",
                        column: x => x.EnvironmentId,
                        principalTable: "environments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_environment_configs_flag_definitions_FlagDefinitionId",
                        column: x => x.FlagDefinitionId,
                        principalTable: "flag_definitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_environment_configs_EnvironmentId",
                table: "environment_configs",
                column: "EnvironmentId");

            migrationBuilder.CreateIndex(
                name: "ux_environment_configs_flag_environment",
                table: "environment_configs",
                columns: new[] { "FlagDefinitionId", "EnvironmentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_flag_definitions_project_key",
                table: "flag_definitions",
                columns: new[] { "ProjectId", "Key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "environment_configs");

            migrationBuilder.DropTable(
                name: "flag_definitions");
        }
    }
}
