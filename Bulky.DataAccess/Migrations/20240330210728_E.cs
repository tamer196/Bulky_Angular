using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BulkyBooks.DataAcces.Migrations
{
    /// <inheritdoc />
    public partial class E : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // PORT-29: these columns only exist on databases that were created by hand before ExtendIdentityUser
            // (which adds them back right after this migration). On an empty database the unconditional DropColumn
            // calls failed, so the migration chain could not be applied from scratch. Dropping only what exists
            // keeps the result identical on old databases and makes the chain work on a new one.
            foreach (var column in new[] { "City", "Name", "PostalCode", "State", "StreetAddress" })
            {
                migrationBuilder.Sql(
                    $"IF COL_LENGTH(N'dbo.AspNetUsers', N'{column}') IS NOT NULL ALTER TABLE [dbo].[AspNetUsers] DROP COLUMN [{column}];");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "City",
                table: "AspNetUsers",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Discriminator",
                table: "AspNetUsers",
                type: "nvarchar(21)",
                maxLength: 21,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "AspNetUsers",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PostalCode",
                table: "AspNetUsers",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "State",
                table: "AspNetUsers",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StreetAddress",
                table: "AspNetUsers",
                type: "nvarchar(max)",
                nullable: true);
        }
    }
}
