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
        migrationBuilder.Sql("DROP TEMPORARY TABLE IF EXISTS `__D16_QuantityValidation`;");
        migrationBuilder.Sql("""
            CREATE TEMPORARY TABLE `__D16_QuantityValidation` (
                `Value` DECIMAL(18,3) NOT NULL,
                CONSTRAINT `CK_D16_QuantityValidation` CHECK (`Value` = FLOOR(`Value`))
            );
            """);
        migrationBuilder.Sql("INSERT INTO `__D16_QuantityValidation` SELECT `Quantity` FROM `WarehouseStocks`;");
        migrationBuilder.Sql("INSERT INTO `__D16_QuantityValidation` SELECT `Quantity` FROM `InvoiceLines`;");
        migrationBuilder.Sql("INSERT INTO `__D16_QuantityValidation` SELECT `Quantity` FROM `ProdInvoiceLines`;");
        migrationBuilder.Sql("DROP TEMPORARY TABLE `__D16_QuantityValidation`;");

        migrationBuilder.Sql("DROP TEMPORARY TABLE IF EXISTS `__D16_UnitPriceValidation`;");
        migrationBuilder.Sql("""
            CREATE TEMPORARY TABLE `__D16_UnitPriceValidation` (
                `Value` DECIMAL(19,3) NOT NULL,
                CONSTRAINT `CK_D16_UnitPriceValidation` CHECK (
                    `Value` >= -999999999999999.999 AND `Value` <= 999999999999999.999)
            );
            """);
        migrationBuilder.Sql("INSERT INTO `__D16_UnitPriceValidation` SELECT `UnitPrice` FROM `InvoiceLines`;");
        migrationBuilder.Sql("INSERT INTO `__D16_UnitPriceValidation` SELECT `UnitPrice` FROM `ProdInvoiceLines`;");
        migrationBuilder.Sql("DROP TEMPORARY TABLE `__D16_UnitPriceValidation`;");

        migrationBuilder.Sql("ALTER TABLE `WarehouseStocks` MODIFY COLUMN `Quantity` BIGINT NOT NULL;");
        migrationBuilder.Sql("ALTER TABLE `InvoiceLines` MODIFY COLUMN `Quantity` BIGINT NOT NULL;");
        migrationBuilder.Sql("ALTER TABLE `ProdInvoiceLines` MODIFY COLUMN `Quantity` BIGINT NOT NULL;");
        migrationBuilder.Sql("ALTER TABLE `InvoiceLines` MODIFY COLUMN `UnitPrice` DECIMAL(18,3) NOT NULL;");
        migrationBuilder.Sql("ALTER TABLE `ProdInvoiceLines` MODIFY COLUMN `UnitPrice` DECIMAL(18,3) NOT NULL;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TEMPORARY TABLE IF EXISTS `__D16_QuantityDownValidation`;");
        migrationBuilder.Sql("""
            CREATE TEMPORARY TABLE `__D16_QuantityDownValidation` (
                `Value` DECIMAL(22,3) NOT NULL,
                CONSTRAINT `CK_D16_QuantityDownValidation` CHECK (
                    `Value` >= -999999999999999.999 AND `Value` <= 999999999999999.999)
            );
            """);
        migrationBuilder.Sql("INSERT INTO `__D16_QuantityDownValidation` SELECT `Quantity` FROM `WarehouseStocks`;");
        migrationBuilder.Sql("INSERT INTO `__D16_QuantityDownValidation` SELECT `Quantity` FROM `InvoiceLines`;");
        migrationBuilder.Sql("INSERT INTO `__D16_QuantityDownValidation` SELECT `Quantity` FROM `ProdInvoiceLines`;");
        migrationBuilder.Sql("DROP TEMPORARY TABLE `__D16_QuantityDownValidation`;");

        migrationBuilder.Sql("DROP TEMPORARY TABLE IF EXISTS `__D16_UnitPriceDownValidation`;");
        migrationBuilder.Sql("""
            CREATE TEMPORARY TABLE `__D16_UnitPriceDownValidation` (
                `Value` DECIMAL(18,3) NOT NULL,
                CONSTRAINT `CK_D16_UnitPriceDownValidation` CHECK (`Value` = ROUND(`Value`, 2))
            );
            """);
        migrationBuilder.Sql("INSERT INTO `__D16_UnitPriceDownValidation` SELECT `UnitPrice` FROM `InvoiceLines`;");
        migrationBuilder.Sql("INSERT INTO `__D16_UnitPriceDownValidation` SELECT `UnitPrice` FROM `ProdInvoiceLines`;");
        migrationBuilder.Sql("DROP TEMPORARY TABLE `__D16_UnitPriceDownValidation`;");

        migrationBuilder.Sql("ALTER TABLE `WarehouseStocks` MODIFY COLUMN `Quantity` DECIMAL(18,3) NOT NULL;");
        migrationBuilder.Sql("ALTER TABLE `InvoiceLines` MODIFY COLUMN `Quantity` DECIMAL(18,3) NOT NULL;");
        migrationBuilder.Sql("ALTER TABLE `ProdInvoiceLines` MODIFY COLUMN `Quantity` DECIMAL(18,3) NOT NULL;");
        migrationBuilder.Sql("ALTER TABLE `InvoiceLines` MODIFY COLUMN `UnitPrice` DECIMAL(18,2) NOT NULL;");
        migrationBuilder.Sql("ALTER TABLE `ProdInvoiceLines` MODIFY COLUMN `UnitPrice` DECIMAL(18,2) NOT NULL;");
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder)
        => ExampleDbContextModelConfiguration.ConfigureForProvider(
            modelBuilder, DatabaseProvider.MySql);
}
