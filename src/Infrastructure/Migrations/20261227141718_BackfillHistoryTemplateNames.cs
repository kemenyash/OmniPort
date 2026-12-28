using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Infrastructure.Migrations;

[DbContext(typeof(OmniPortDataContext))]
[Migration("20261227141718_BackfillHistoryTemplateNames")]
public sealed class BackfillHistoryTemplateNames : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE file_conversion_history
            SET mapping_template_name = (SELECT name FROM template_mapping WHERE id = mapping_template_id)
            WHERE mapping_template_name IS NULL;
            UPDATE url_conversion_history
            SET mapping_template_name = (SELECT name FROM template_mapping WHERE id = mapping_template_id)
            WHERE mapping_template_name IS NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The schema downgrade removes the snapshot columns.
    }
}
