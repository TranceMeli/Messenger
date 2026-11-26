using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Messenger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MatchingAndGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConversationGoals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    Key = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConversationGoals", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Groups",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    Topic = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Mode = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    TargetSize = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LastActivityAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Groups", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "InterestCategories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    Key = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InterestCategories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MatchingPreferences",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Mode = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    GroupSize = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Openness = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Intensity = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ActivityTimes = table.Column<int>(type: "INTEGER", nullable: false),
                    AllowAssignments = table.Column<bool>(type: "INTEGER", nullable: false),
                    OnboardingCompletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchingPreferences", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_MatchingPreferences_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserGoals",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    GoalId = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserGoals", x => new { x.UserId, x.GoalId });
                    table.ForeignKey(
                        name: "FK_UserGoals_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserGoals_ConversationGoals_GoalId",
                        column: x => x.GoalId,
                        principalTable: "ConversationGoals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GroupJoinHistory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    GroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Event = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GroupJoinHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GroupJoinHistory_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GroupJoinHistory_Groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "Groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GroupMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    GroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Role = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    IsMuted = table.Column<bool>(type: "INTEGER", nullable: false),
                    JoinedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LeftAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GroupMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GroupMembers_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GroupMembers_Groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "Groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MatchingResults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    GroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Mode = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Score = table.Column<double>(type: "REAL", nullable: false),
                    Reasons = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchingResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MatchingResults_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MatchingResults_Groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "Groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Interests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CategoryId = table.Column<int>(type: "INTEGER", nullable: false),
                    Key = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    SuggestedByUserId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Interests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Interests_AspNetUsers_SuggestedByUserId",
                        column: x => x.SuggestedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Interests_InterestCategories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "InterestCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GroupAssignments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    GroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MatchingResultId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AssignedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GroupAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GroupAssignments_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GroupAssignments_Groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "Groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GroupAssignments_MatchingResults_MatchingResultId",
                        column: x => x.MatchingResultId,
                        principalTable: "MatchingResults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GroupInterests",
                columns: table => new
                {
                    GroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                    InterestId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GroupInterests", x => new { x.GroupId, x.InterestId });
                    table.ForeignKey(
                        name: "FK_GroupInterests_Groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "Groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GroupInterests_Interests_InterestId",
                        column: x => x.InterestId,
                        principalTable: "Interests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UserInterests",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    InterestId = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserInterests", x => new { x.UserId, x.InterestId });
                    table.ForeignKey(
                        name: "FK_UserInterests_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserInterests_Interests_InterestId",
                        column: x => x.InterestId,
                        principalTable: "Interests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "ConversationGoals",
                columns: new[] { "Id", "Description", "Key", "Name", "SortOrder" },
                values: new object[,]
                {
                    { 1, "Offen für neue Kontakte", "new-people", "Neue Menschen kennenlernen", 1 },
                    { 2, "Locker quatschen", "casual-chat", "Ungezwungener Austausch", 2 },
                    { 3, "Zusammen spielen, hören, schauen", "shared-hobbies", "Gemeinsame Hobbys", 3 },
                    { 4, "Voneinander lernen", "learning", "Lernen und Wissensaustausch", 4 },
                    { 5, "Etwas zusammen bauen oder gestalten", "shared-projects", "Gemeinsame Projekte", 5 },
                    { 6, "Gemeinsam etwas unternehmen", "leisure-activities", "Freizeitaktivitäten", 6 },
                    { 7, "Meinungen austauschen", "discussions", "Diskussionen und unterschiedliche Perspektiven", 7 },
                    { 8, "Gemeinsam kreativ arbeiten", "creative-collaboration", "Kreative Zusammenarbeit", 8 }
                });

            migrationBuilder.InsertData(
                table: "InterestCategories",
                columns: new[] { "Id", "Key", "Name", "SortOrder" },
                values: new object[,]
                {
                    { 1, "kreativ", "Kreativ", 1 },
                    { 2, "technik-wissen", "Technik & Wissen", 2 },
                    { 3, "freizeit", "Freizeit", 3 }
                });

            migrationBuilder.InsertData(
                table: "Interests",
                columns: new[] { "Id", "CategoryId", "CreatedAt", "Key", "Name", "Status", "SuggestedByUserId" },
                values: new object[,]
                {
                    { 1, 1, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "zeichnen", "Zeichnen", "Approved", null },
                    { 2, 1, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "musik", "Musik", "Approved", null },
                    { 3, 1, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "musikproduktion", "Musikproduktion", "Approved", null },
                    { 4, 1, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "fotografie", "Fotografie", "Approved", null },
                    { 5, 1, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "kreative-projekte", "Kreative Projekte", "Approved", null },
                    { 6, 2, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "programmierung", "Programmierung", "Approved", null },
                    { 7, 2, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "technologie", "Technologie", "Approved", null },
                    { 8, 2, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "wissenschaft", "Wissenschaft", "Approved", null },
                    { 9, 2, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "gesellschaft", "Gesellschaft", "Approved", null },
                    { 10, 3, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "gaming", "Gaming", "Approved", null },
                    { 11, 3, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "filme-und-serien", "Filme und Serien", "Approved", null },
                    { 12, 3, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "buecher", "Bücher", "Approved", null },
                    { 13, 3, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "sport", "Sport", "Approved", null },
                    { 14, 3, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "kochen", "Kochen", "Approved", null },
                    { 15, 3, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "reisen", "Reisen", "Approved", null }
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConversationGoals_Key",
                table: "ConversationGoals",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GroupAssignments_GroupId",
                table: "GroupAssignments",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_GroupAssignments_MatchingResultId",
                table: "GroupAssignments",
                column: "MatchingResultId");

            migrationBuilder.CreateIndex(
                name: "IX_GroupAssignments_UserId_AssignedAt",
                table: "GroupAssignments",
                columns: new[] { "UserId", "AssignedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_GroupInterests_InterestId",
                table: "GroupInterests",
                column: "InterestId");

            migrationBuilder.CreateIndex(
                name: "IX_GroupJoinHistory_GroupId",
                table: "GroupJoinHistory",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_GroupJoinHistory_UserId_GroupId",
                table: "GroupJoinHistory",
                columns: new[] { "UserId", "GroupId" });

            migrationBuilder.CreateIndex(
                name: "IX_GroupMembers_GroupId_UserId",
                table: "GroupMembers",
                columns: new[] { "GroupId", "UserId" },
                unique: true,
                filter: "\"Status\" = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_GroupMembers_UserId_Status",
                table: "GroupMembers",
                columns: new[] { "UserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Groups_Status",
                table: "Groups",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_InterestCategories_Key",
                table: "InterestCategories",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Interests_CategoryId_Status",
                table: "Interests",
                columns: new[] { "CategoryId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Interests_Key",
                table: "Interests",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Interests_SuggestedByUserId",
                table: "Interests",
                column: "SuggestedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_MatchingPreferences_AllowAssignments_OnboardingCompletedAt",
                table: "MatchingPreferences",
                columns: new[] { "AllowAssignments", "OnboardingCompletedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_MatchingResults_GroupId",
                table: "MatchingResults",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_MatchingResults_UserId_CreatedAt",
                table: "MatchingResults",
                columns: new[] { "UserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_UserGoals_GoalId",
                table: "UserGoals",
                column: "GoalId");

            migrationBuilder.CreateIndex(
                name: "IX_UserInterests_InterestId",
                table: "UserInterests",
                column: "InterestId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GroupAssignments");

            migrationBuilder.DropTable(
                name: "GroupInterests");

            migrationBuilder.DropTable(
                name: "GroupJoinHistory");

            migrationBuilder.DropTable(
                name: "GroupMembers");

            migrationBuilder.DropTable(
                name: "MatchingPreferences");

            migrationBuilder.DropTable(
                name: "UserGoals");

            migrationBuilder.DropTable(
                name: "UserInterests");

            migrationBuilder.DropTable(
                name: "MatchingResults");

            migrationBuilder.DropTable(
                name: "ConversationGoals");

            migrationBuilder.DropTable(
                name: "Interests");

            migrationBuilder.DropTable(
                name: "Groups");

            migrationBuilder.DropTable(
                name: "InterestCategories");
        }
    }
}
