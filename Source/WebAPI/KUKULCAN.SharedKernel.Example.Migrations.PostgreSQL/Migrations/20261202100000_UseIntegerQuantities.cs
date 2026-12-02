using KUKULCAN.SharedKernel.Database.Configuration;
using KUKULCAN.SharedKernel.Example.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace KUKULCAN.SharedKernel.Example.Migrations.PostgreSQL.Migrations;

[DbContext(typeof(ExampleDbContext))]
[Migration("20261202100000_UseIntegerQuantities")]
public partial class UseIntegerQuantities : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM "Example"."WarehouseStocks" WHERE "Quantity" <> FLOOR("Quantity"))
                   OR EXISTS (SELECT 1 FROM "Example"."InvoiceLines" WHERE "Quantity" <> FLOOR("Quantity"))
                   OR EXISTS (SELECT 1 FROM "Example"."ProdInvoiceLines" WHERE "Quantity" <> FLOOR("Quantity")) THEN
                    RAISE EXCEPTION 'D-16 migration aborted: existing quantity values contain fractions.';
                END IF;

                IF EXISTS (SELECT 1 FROM "Example"."InvoiceLines" WHERE "UnitPrice" < -999999999999999.999 OR "UnitPrice" > 999999999999999.999)
                   OR EXISTS (SELECT 1 FROM "Example"."ProdInvoiceLines" WHERE "UnitPrice" < -999999999999999.999 OR "UnitPrice" > 999999999999999.999) THEN
                    RAISE EXCEPTION 'D-16 migration aborted: existing UnitPrice values exceed numeric(18,3).';
                END IF;
            END $$;

            ALTER TABLE "Example"."WarehouseStocks"
                ALTER COLUMN "Quantity" TYPE bigint USING "Quantity"::bigint;
            ALTER TABLE "Example"."InvoiceLines"
                ALTER COLUMN "Quantity" TYPE bigint USING "Quantity"::bigint;
            ALTER TABLE "Example"."ProdInvoiceLines"
                ALTER COLUMN "Quantity" TYPE bigint USING "Quantity"::bigint;

            ALTER TABLE "Example"."InvoiceLines"
                ALTER COLUMN "UnitPrice" TYPE numeric(18,3) USING "UnitPrice"::numeric(18,3);
            ALTER TABLE "Example"."ProdInvoiceLines"
                ALTER COLUMN "UnitPrice" TYPE numeric(18,3) USING "UnitPrice"::numeric(18,3);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM "Example"."WarehouseStocks" WHERE "Quantity" < -999999999999999 OR "Quantity" > 999999999999999)
                   OR EXISTS (SELECT 1 FROM "Example"."InvoiceLines" WHERE "Quantity" < -999999999999999 OR "Quantity" > 999999999999999)
                   OR EXISTS (SELECT 1 FROM "Example"."ProdInvoiceLines" WHERE "Quantity" < -999999999999999 OR "Quantity" > 999999999999999) THEN
                    RAISE EXCEPTION 'D-16 rollback aborted: quantity values exceed numeric(18,3).';
                END IF;

                IF EXISTS (SELECT 1 FROM "Example"."InvoiceLines" WHERE "UnitPrice" <> ROUND("UnitPrice", 2))
                   OR EXISTS (SELECT 1 FROM "Example"."ProdInvoiceLines" WHERE "UnitPrice" <> ROUND("UnitPrice", 2)) THEN
                    RAISE EXCEPTION 'D-16 rollback aborted: UnitPrice values contain more than two decimal places.';
                END IF;
            END $$;

            ALTER TABLE "Example"."WarehouseStocks"
                ALTER COLUMN "Quantity" TYPE numeric(18,3) USING "Quantity"::numeric(18,3);
            ALTER TABLE "Example"."InvoiceLines"
                ALTER COLUMN "Quantity" TYPE numeric(18,3) USING "Quantity"::numeric(18,3);
            ALTER TABLE "Example"."ProdInvoiceLines"
                ALTER COLUMN "Quantity" TYPE numeric(18,3) USING "Quantity"::numeric(18,3);

            ALTER TABLE "Example"."InvoiceLines"
                ALTER COLUMN "UnitPrice" TYPE numeric(18,2) USING "UnitPrice"::numeric(18,2);
            ALTER TABLE "Example"."ProdInvoiceLines"
                ALTER COLUMN "UnitPrice" TYPE numeric(18,2) USING "UnitPrice"::numeric(18,2);
            """);
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder)
        => ExampleDbContextModelConfiguration.ConfigureForProvider(
            modelBuilder, DatabaseProvider.PostgresSql);
}
