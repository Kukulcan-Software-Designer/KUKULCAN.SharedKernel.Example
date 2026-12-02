using KUKULCAN.SharedKernel.Database.Configuration;
using KUKULCAN.SharedKernel.Example.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace KUKULCAN.SharedKernel.Example.Migrations.MySQL.Migrations;

[DbContext(typeof(ExampleDbContext))]
[Migration("20261202100000_UseIntegerQuantities")]
public partial class UseIntegerQuantities : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddCheckConstraint(
            name: "CK_InvoiceLines_UnitPrice_18_3_Range",
            table: "InvoiceLines",
            sql: "`UnitPrice` >= -999999999999999.999 AND `UnitPrice` <= 999999999999999.999");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ProdInvoiceLines_UnitPrice_18_3_Range",
            table: "ProdInvoiceLines",
            sql: "`UnitPrice` >= -999999999999999.999 AND `UnitPrice` <= 999999999999999.999");

        migrationBuilder.AddCheckConstraint(
            name: "CK_WarehouseStocks_Quantity_WholeNumber",
            table: "WarehouseStocks",
            sql: "`Quantity` = FLOOR(`Quantity`)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_InvoiceLines_Quantity_WholeNumber",
            table: "InvoiceLines",
            sql: "`Quantity` = FLOOR(`Quantity`)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ProdInvoiceLines_Quantity_WholeNumber",
            table: "ProdInvoiceLines",
            sql: "`Quantity` = FLOOR(`Quantity`)");

        migrationBuilder.AlterColumn<long>(
            name: "Quantity",
            table: "WarehouseStocks",
            type: "bigint",
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "decimal(18,3)",
            oldPrecision: 18,
            oldScale: 3);

        migrationBuilder.AlterColumn<long>(
            name: "Quantity",
            table: "InvoiceLines",
            type: "bigint",
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "decimal(18,3)",
            oldPrecision: 18,
            oldScale: 3);

        migrationBuilder.AlterColumn<long>(
            name: "Quantity",
            table: "ProdInvoiceLines",
            type: "bigint",
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "decimal(18,3)",
            oldPrecision: 18,
            oldScale: 3);

        migrationBuilder.AlterColumn<decimal>(
            name: "UnitPrice",
            table: "InvoiceLines",
            type: "decimal(18,3)",
            precision: 18,
            scale: 3,
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "decimal(18,2)",
            oldPrecision: 18,
            oldScale: 2);

        migrationBuilder.AlterColumn<decimal>(
            name: "UnitPrice",
            table: "ProdInvoiceLines",
            type: "decimal(18,3)",
            precision: 18,
            scale: 3,
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "decimal(18,2)",
            oldPrecision: 18,
            oldScale: 2);

        migrationBuilder.DropCheckConstraint(
            name: "CK_InvoiceLines_UnitPrice_18_3_Range",
            table: "InvoiceLines"
        );

        migrationBuilder.DropCheckConstraint(
            name: "CK_ProdInvoiceLines_UnitPrice_18_3_Range",
            table: "ProdInvoiceLines"
        );

        migrationBuilder.DropCheckConstraint(
            name: "CK_WarehouseStocks_Quantity_WholeNumber",
            table: "WarehouseStocks"
);

        migrationBuilder.DropCheckConstraint(
            name: "CK_InvoiceLines_Quantity_WholeNumber",
            table: "InvoiceLines"
);

        migrationBuilder.DropCheckConstraint(
            name: "CK_ProdInvoiceLines_Quantity_WholeNumber",
            table: "ProdInvoiceLines"
);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddCheckConstraint(
            name: "CK_InvoiceLines_UnitPrice_TwoDecimalPlaces",
            table: "InvoiceLines",
            sql: "`UnitPrice` = ROUND(`UnitPrice`, 2)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ProdInvoiceLines_UnitPrice_TwoDecimalPlaces",
            table: "ProdInvoiceLines",
            sql: "`UnitPrice` = ROUND(`UnitPrice`, 2)");

        migrationBuilder.AlterColumn<decimal>(
            name: "Quantity",
            table: "WarehouseStocks",
            type: "decimal(18,3)",
            precision: 18,
            scale: 3,
            nullable: false,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AlterColumn<decimal>(
            name: "Quantity",
            table: "InvoiceLines",
            type: "decimal(18,3)",
            precision: 18,
            scale: 3,
            nullable: false,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AlterColumn<decimal>(
            name: "Quantity",
            table: "ProdInvoiceLines",
            type: "decimal(18,3)",
            precision: 18,
            scale: 3,
            nullable: false,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AlterColumn<decimal>(
            name: "UnitPrice",
            table: "InvoiceLines",
            type: "decimal(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "decimal(18,3)",
            oldPrecision: 18,
            oldScale: 3);

        migrationBuilder.AlterColumn<decimal>(
            name: "UnitPrice",
            table: "ProdInvoiceLines",
            type: "decimal(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "decimal(18,3)",
            oldPrecision: 18,
            oldScale: 3);
        migrationBuilder.DropCheckConstraint(
            name: "CK_InvoiceLines_UnitPrice_TwoDecimalPlaces",
            table: "InvoiceLines"
        );

        migrationBuilder.DropCheckConstraint(
            name: "CK_ProdInvoiceLines_UnitPrice_TwoDecimalPlaces",
            table: "ProdInvoiceLines"
        );

    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder)
        => ExampleDbContextModelConfiguration.ConfigureForProvider(
            modelBuilder, DatabaseProvider.MySql);
}
