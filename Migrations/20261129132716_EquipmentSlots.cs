using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Myria.Server.ClassicRealm.Migrations
{
    /// <inheritdoc />
    public partial class EquipmentSlots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EquipmentJson",
                table: "Characters",
                type: "TEXT",
                nullable: true);

            // keep what characters wear: the old three slots become the first entries of the slot list
            migrationBuilder.Sql(@"UPDATE Characters SET EquipmentJson = '[' || rtrim((CASE WHEN WeaponItemId IS NOT NULL AND WeaponItemId <> '' THEN json_object('Slot', 'Weapon', 'ItemId', WeaponItemId, 'UpgradeLevel', WeaponUpgradeLevel, 'CraftQuality', WeaponCraftQuality) || ',' ELSE '' END) || (CASE WHEN ArmorItemId IS NOT NULL AND ArmorItemId <> '' THEN json_object('Slot', 'Armor', 'ItemId', ArmorItemId, 'UpgradeLevel', ArmorUpgradeLevel, 'CraftQuality', ArmorCraftQuality) || ',' ELSE '' END) || (CASE WHEN AccessoryItemId IS NOT NULL AND AccessoryItemId <> '' THEN json_object('Slot', 'Accessory', 'ItemId', AccessoryItemId, 'UpgradeLevel', AccessoryUpgradeLevel, 'CraftQuality', AccessoryCraftQuality) || ',' ELSE '' END), ',') || ']' WHERE COALESCE(NULLIF(WeaponItemId, ''), NULLIF(ArmorItemId, ''), NULLIF(AccessoryItemId, '')) IS NOT NULL;");

            migrationBuilder.DropColumn(
                name: "AccessoryCraftQuality",
                table: "Characters");

            migrationBuilder.DropColumn(
                name: "AccessoryItemId",
                table: "Characters");

            migrationBuilder.DropColumn(
                name: "AccessoryUpgradeLevel",
                table: "Characters");

            migrationBuilder.DropColumn(
                name: "ArmorCraftQuality",
                table: "Characters");

            migrationBuilder.DropColumn(
                name: "ArmorItemId",
                table: "Characters");

            migrationBuilder.DropColumn(
                name: "ArmorUpgradeLevel",
                table: "Characters");

            migrationBuilder.DropColumn(
                name: "WeaponCraftQuality",
                table: "Characters");

            migrationBuilder.DropColumn(
                name: "WeaponItemId",
                table: "Characters");

            migrationBuilder.DropColumn(
                name: "WeaponUpgradeLevel",
                table: "Characters");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EquipmentJson",
                table: "Characters");

            migrationBuilder.AddColumn<float>(
                name: "AccessoryCraftQuality",
                table: "Characters",
                type: "REAL",
                nullable: false,
                defaultValue: 0f);

            migrationBuilder.AddColumn<string>(
                name: "AccessoryItemId",
                table: "Characters",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AccessoryUpgradeLevel",
                table: "Characters",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<float>(
                name: "ArmorCraftQuality",
                table: "Characters",
                type: "REAL",
                nullable: false,
                defaultValue: 0f);

            migrationBuilder.AddColumn<string>(
                name: "ArmorItemId",
                table: "Characters",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArmorUpgradeLevel",
                table: "Characters",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<float>(
                name: "WeaponCraftQuality",
                table: "Characters",
                type: "REAL",
                nullable: false,
                defaultValue: 0f);

            migrationBuilder.AddColumn<string>(
                name: "WeaponItemId",
                table: "Characters",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WeaponUpgradeLevel",
                table: "Characters",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }
    }
}
