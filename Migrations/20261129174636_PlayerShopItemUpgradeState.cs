using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Myria.Server.ClassicRealm.Migrations
{
    /// <inheritdoc />
    public partial class PlayerShopItemUpgradeState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PlayerShopItems_PlayerShopId_ItemId",
                table: "PlayerShopItems");

            migrationBuilder.AddColumn<float>(
                name: "CraftQuality",
                table: "PlayerShopItems",
                type: "REAL",
                nullable: false,
                defaultValue: 1f);

            migrationBuilder.AddColumn<int>(
                name: "UpgradeLevel",
                table: "PlayerShopItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_PlayerShopItems_PlayerShopId_ItemId_UpgradeLevel_CraftQuality",
                table: "PlayerShopItems",
                columns: new[] { "PlayerShopId", "ItemId", "UpgradeLevel", "CraftQuality" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PlayerShopItems_PlayerShopId_ItemId_UpgradeLevel_CraftQuality",
                table: "PlayerShopItems");

            migrationBuilder.DropColumn(
                name: "CraftQuality",
                table: "PlayerShopItems");

            migrationBuilder.DropColumn(
                name: "UpgradeLevel",
                table: "PlayerShopItems");

            migrationBuilder.CreateIndex(
                name: "IX_PlayerShopItems_PlayerShopId_ItemId",
                table: "PlayerShopItems",
                columns: new[] { "PlayerShopId", "ItemId" },
                unique: true);
        }
    }
}
