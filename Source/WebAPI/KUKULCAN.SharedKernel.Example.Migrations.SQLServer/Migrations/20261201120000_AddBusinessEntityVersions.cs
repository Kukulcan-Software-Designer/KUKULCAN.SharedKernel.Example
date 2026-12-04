using Microsoft.EntityFrameworkCore.Migrations;

namespace KUKULCAN.SharedKernel.Example.Migrations.SQLServer.Migrations;

public partial class AddBusinessEntityVersions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "Version",
            schema: "Example", table: "Clients",
            type: "int",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.AddColumn<int>(
            name: "Version",
            schema: "Example", table: "Providers",
            type: "int",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.AddColumn<int>(
            name: "Version",
            schema: "Example", table: "Products",
            type: "int",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.AddColumn<int>(
            name: "Version",
            schema: "Example", table: "Warehouses",
            type: "int",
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
