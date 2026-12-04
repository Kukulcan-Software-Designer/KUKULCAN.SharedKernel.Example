using Microsoft.EntityFrameworkCore.Migrations;

namespace KUKULCAN.SharedKernel.Example.Migrations.PostgreSQL.Migrations;

public partial class AddBusinessEntityVersions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "Version",
            schema: "Example", table: "Clients",
            type: "integer",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.AddColumn<int>(
            name: "Version",
            schema: "Example", table: "Providers",
            type: "integer",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.AddColumn<int>(
            name: "Version",
            schema: "Example", table: "Products",
            type: "integer",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.AddColumn<int>(
            name: "Version",
            schema: "Example", table: "Warehouses",
            type: "integer",
            nullable: false,
            defaultValue: 1);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Version",
            schema: "Example", table: "Warehouses");

        migrationBuilder.DropColumn(
            name: "Version",
            schema: "Example", table: "Products");

        migrationBuilder.DropColumn(
            name: "Version",
            schema: "Example", table: "Providers");

        migrationBuilder.DropColumn(
            name: "Version",
            schema: "Example", table: "Clients");
    }
}
