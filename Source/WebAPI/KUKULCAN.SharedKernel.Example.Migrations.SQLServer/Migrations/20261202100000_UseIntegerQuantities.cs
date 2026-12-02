using KUKULCAN.SharedKernel.Database.Configuration;
using KUKULCAN.SharedKernel.Example.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace KUKULCAN.SharedKernel.Example.Migrations.SQLServer.Migrations;

[DbContext(typeof(ExampleDbContext))]
[Migration("20261202100000_UseIntegerQuantities")]
public partial class UseIntegerQuantities : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM [Example].[WarehouseStocks] WHERE [Quantity] <> FLOOR([Quantity]))
               OR EXISTS (SELECT 1 FROM [Example].[InvoiceLines] WHERE [Quantity] <> FLOOR([Quantity]))
               OR EXISTS (SELECT 1 FROM [Example].[ProdInvoiceLines] WHERE [Quantity] <> FLOOR([Quantity]))
            BEGIN
                ;THROW 51000, 'D-16 migration aborted: existing quantity values contain fractions.', 1;
            END;

            IF EXISTS (SELECT 1 FROM [Example].[InvoiceLines] WHERE [UnitPrice] < -999999999999999.999 OR [UnitPrice] > 999999999999999.999)
               OR EXISTS (SELECT 1 FROM [Example].[ProdInvoiceLines] WHERE [UnitPrice] < -999999999999999.999 OR [UnitPrice] > 999999999999999.999)
            BEGIN
                ;THROW 51001, 'D-16 migration aborted: existing UnitPrice values exceed decimal(18,3).', 1;
            END;

            ALTER TABLE [Example].[WarehouseStocks] ALTER COLUMN [Quantity] bigint NOT NULL;
            ALTER TABLE [Example].[InvoiceLines] ALTER COLUMN [Quantity] bigint NOT NULL;
            ALTER TABLE [Example].[ProdInvoiceLines] ALTER COLUMN [Quantity] bigint NOT NULL;

            ALTER TABLE [Example].[InvoiceLines] ALTER COLUMN [UnitPrice] decimal(18,3) NOT NULL;
            ALTER TABLE [Example].[ProdInvoiceLines] ALTER COLUMN [UnitPrice] decimal(18,3) NOT NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM [Example].[WarehouseStocks] WHERE [Quantity] < -999999999999999 OR [Quantity] > 999999999999999)
               OR EXISTS (SELECT 1 FROM [Example].[InvoiceLines] WHERE [Quantity] < -999999999999999 OR [Quantity] > 999999999999999)
               OR EXISTS (SELECT 1 FROM [Example].[ProdInvoiceLines] WHERE [Quantity] < -999999999999999 OR [Quantity] > 999999999999999)
            BEGIN
                ;THROW 51002, 'D-16 rollback aborted: quantity values exceed decimal(18,3).', 1;
            END;

            IF EXISTS (SELECT 1 FROM [Example].[InvoiceLines] WHERE [UnitPrice] <> ROUND([UnitPrice], 2))
               OR EXISTS (SELECT 1 FROM [Example].[ProdInvoiceLines] WHERE [UnitPrice] <> ROUND([UnitPrice], 2))
            BEGIN
                ;THROW 51003, 'D-16 rollback aborted: UnitPrice values contain more than two decimal places.', 1;
            END;

            ALTER TABLE [Example].[WarehouseStocks] ALTER COLUMN [Quantity] decimal(18,3) NOT NULL;
            ALTER TABLE [Example].[InvoiceLines] ALTER COLUMN [Quantity] decimal(18,3) NOT NULL;
            ALTER TABLE [Example].[ProdInvoiceLines] ALTER COLUMN [Quantity] decimal(18,3) NOT NULL;

            ALTER TABLE [Example].[InvoiceLines] ALTER COLUMN [UnitPrice] decimal(18,2) NOT NULL;
            ALTER TABLE [Example].[ProdInvoiceLines] ALTER COLUMN [UnitPrice] decimal(18,2) NOT NULL;
            """);
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder)
        => ExampleDbContextModelConfiguration.ConfigureForProvider(
            modelBuilder, DatabaseProvider.SqlServer);
}
