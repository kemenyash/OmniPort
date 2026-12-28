using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrepareTransformationHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_file_conversion_history_template_mapping_mapping_template_id",
                table: "file_conversion_history");

            migrationBuilder.DropForeignKey(
                name: "FK_url_conversion_history_template_mapping_mapping_template_id",
                table: "url_conversion_history");

            migrationBuilder.AddColumn<bool>(
                name: "is_paused",
                table: "url_file_getting",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "last_check_status",
                table: "url_file_getting",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "last_checked_at_utc",
                table: "url_file_getting",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "mapping_version_id",
                table: "url_file_getting",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "mapping_template_id",
                table: "url_conversion_history",
                type: "INTEGER",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "INTEGER");

            migrationBuilder.AddColumn<string>(
                name: "mapping_template_name",
                table: "url_conversion_history",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "mapping_version_id",
                table: "url_conversion_history",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "mapping_template_id",
                table: "file_conversion_history",
                type: "INTEGER",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "INTEGER");

            migrationBuilder.AddColumn<string>(
                name: "mapping_template_name",
                table: "file_conversion_history",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "mapping_version_id",
                table: "file_conversion_history",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "mapping_version",
                columns: table => new
                {
                    id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    mapping_template_id = table.Column<int>(type: "INTEGER", nullable: false),
                    version_number = table.Column<int>(type: "INTEGER", nullable: false),
                    definition_json = table.Column<string>(type: "TEXT", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mapping_version", x => x.id);
                    table.ForeignKey(
                        name: "FK_mapping_version_template_mapping_mapping_template_id",
                        column: x => x.mapping_template_id,
                        principalTable: "template_mapping",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_url_file_getting_mapping_version_id",
                table: "url_file_getting",
                column: "mapping_version_id");

            migrationBuilder.CreateIndex(
                name: "IX_url_conversion_history_mapping_version_id",
                table: "url_conversion_history",
                column: "mapping_version_id");

            migrationBuilder.CreateIndex(
                name: "IX_file_conversion_history_mapping_version_id",
                table: "file_conversion_history",
                column: "mapping_version_id");

            migrationBuilder.CreateIndex(
                name: "IX_mapping_version_mapping_template_id_version_number",
                table: "mapping_version",
                columns: new[] { "mapping_template_id", "version_number" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_file_conversion_history_mapping_version_mapping_version_id",
                table: "file_conversion_history",
                column: "mapping_version_id",
                principalTable: "mapping_version",
                principalColumn: "id");

            migrationBuilder.AddForeignKey(
                name: "FK_file_conversion_history_template_mapping_mapping_template_id",
                table: "file_conversion_history",
                column: "mapping_template_id",
                principalTable: "template_mapping",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_url_conversion_history_mapping_version_mapping_version_id",
                table: "url_conversion_history",
                column: "mapping_version_id",
                principalTable: "mapping_version",
                principalColumn: "id");

            migrationBuilder.AddForeignKey(
                name: "FK_url_conversion_history_template_mapping_mapping_template_id",
                table: "url_conversion_history",
                column: "mapping_template_id",
                principalTable: "template_mapping",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_url_file_getting_mapping_version_mapping_version_id",
                table: "url_file_getting",
                column: "mapping_version_id",
                principalTable: "mapping_version",
                principalColumn: "id");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_file_conversion_history_mapping_version_mapping_version_id",
                table: "file_conversion_history");

            migrationBuilder.DropForeignKey(
                name: "FK_file_conversion_history_template_mapping_mapping_template_id",
                table: "file_conversion_history");

            migrationBuilder.DropForeignKey(
                name: "FK_url_conversion_history_mapping_version_mapping_version_id",
                table: "url_conversion_history");

            migrationBuilder.DropForeignKey(
                name: "FK_url_conversion_history_template_mapping_mapping_template_id",
                table: "url_conversion_history");

            migrationBuilder.DropForeignKey(
                name: "FK_url_file_getting_mapping_version_mapping_version_id",
                table: "url_file_getting");

            migrationBuilder.DropTable(
                name: "mapping_version");

            migrationBuilder.DropIndex(
                name: "IX_url_file_getting_mapping_version_id",
                table: "url_file_getting");

            migrationBuilder.DropIndex(
                name: "IX_url_conversion_history_mapping_version_id",
                table: "url_conversion_history");

            migrationBuilder.DropIndex(
                name: "IX_file_conversion_history_mapping_version_id",
                table: "file_conversion_history");

            migrationBuilder.DropColumn(
                name: "is_paused",
                table: "url_file_getting");

            migrationBuilder.DropColumn(
                name: "last_check_status",
                table: "url_file_getting");

            migrationBuilder.DropColumn(
                name: "last_checked_at_utc",
                table: "url_file_getting");

            migrationBuilder.DropColumn(
                name: "mapping_version_id",
                table: "url_file_getting");

            migrationBuilder.DropColumn(
                name: "mapping_template_name",
                table: "url_conversion_history");

            migrationBuilder.DropColumn(
                name: "mapping_version_id",
                table: "url_conversion_history");

            migrationBuilder.DropColumn(
                name: "mapping_template_name",
                table: "file_conversion_history");

            migrationBuilder.DropColumn(
                name: "mapping_version_id",
                table: "file_conversion_history");

            migrationBuilder.AlterColumn<int>(
                name: "mapping_template_id",
                table: "url_conversion_history",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "INTEGER",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "mapping_template_id",
                table: "file_conversion_history",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "INTEGER",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_file_conversion_history_template_mapping_mapping_template_id",
                table: "file_conversion_history",
                column: "mapping_template_id",
                principalTable: "template_mapping",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_url_conversion_history_template_mapping_mapping_template_id",
                table: "url_conversion_history",
                column: "mapping_template_id",
                principalTable: "template_mapping",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
