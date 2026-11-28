using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Messenger.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Volltextindex für die Suche (PostgreSQL, ADR-008). Er ist reines SQL und kein Teil des EF-Modells, darum bleibt der
    /// Modell-Snapshot unverändert. Pro Nachricht gibt es eine Zeile mit Text und Dateiname als <c>tsvector</c>. Gelöschte
    /// Nachrichten haben keine Zeile. Trigger halten den Index aktuell, auch wenn jemand außerhalb der API Daten ändert.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261128104600_MessageSearch")]
    public partial class MessageSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Akzente fallen weg ("café" findet "cafe"), und zwar in Index, Anfrage und Auszug gleichermaßen, weil das
            // Wörterbuch Teil der Konfiguration ist. Kein Stemming: Mit Wortanfängen als Suchbegriff verhält es sich
            // unvorhersehbar. Die Erweiterung unaccent ist ab PostgreSQL 13 "trusted" und braucht keinen Superuser.
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS unaccent;");
            migrationBuilder.Sql("CREATE TEXT SEARCH CONFIGURATION weeoo (COPY = simple);");
            migrationBuilder.Sql("ALTER TEXT SEARCH CONFIGURATION weeoo ALTER MAPPING FOR hword, hword_part, word WITH unaccent, simple;");

            // Wird eine Nachricht gelöscht, verschwindet ihre Zeile mit (ON DELETE CASCADE).
            migrationBuilder.Sql(@"CREATE TABLE ""MessageSearch"" (
                ""MessageId"" uuid PRIMARY KEY REFERENCES ""Messages"" (""Id"") ON DELETE CASCADE,
                ""ConversationId"" uuid NOT NULL,
                ""Document"" tsvector NOT NULL);");
            migrationBuilder.Sql(@"CREATE INDEX ""IX_MessageSearch_Document"" ON ""MessageSearch"" USING GIN (""Document"");");
            migrationBuilder.Sql(@"CREATE INDEX ""IX_MessageSearch_ConversationId"" ON ""MessageSearch"" (""ConversationId"");");

            // Baut die Zeile einer Nachricht neu: bei einer gelöschten Nachricht gibt es keine.
            migrationBuilder.Sql(@"CREATE FUNCTION ""MessageSearch_Refresh""(message uuid) RETURNS void AS $$
                BEGIN
                    DELETE FROM ""MessageSearch"" WHERE ""MessageId"" = message;
                    INSERT INTO ""MessageSearch"" (""MessageId"", ""ConversationId"", ""Document"")
                    SELECT m.""Id"", m.""ConversationId"", to_tsvector('weeoo', m.""Body"" || ' ' || COALESCE(a.""FileName"", ''))
                    FROM ""Messages"" m
                    LEFT JOIN ""MessageAttachments"" a ON a.""MessageId"" = m.""Id""
                    WHERE m.""Id"" = message AND m.""DeletedAt"" IS NULL;
                END;
                $$ LANGUAGE plpgsql;");

            migrationBuilder.Sql(@"CREATE FUNCTION ""MessageSearch_OnMessage""() RETURNS trigger AS $$
                BEGIN
                    PERFORM ""MessageSearch_Refresh""(NEW.""Id"");
                    RETURN NULL;
                END;
                $$ LANGUAGE plpgsql;");
            migrationBuilder.Sql(@"CREATE TRIGGER ""MessageSearch_Message""
                AFTER INSERT OR UPDATE OF ""Body"", ""DeletedAt"" ON ""Messages""
                FOR EACH ROW EXECUTE FUNCTION ""MessageSearch_OnMessage""();");

            // Die Datei kommt nach der Nachricht in die Datenbank, ihr Name wird in die vorhandene Zeile geschrieben.
            migrationBuilder.Sql(@"CREATE FUNCTION ""MessageSearch_OnAttachment""() RETURNS trigger AS $$
                BEGIN
                    PERFORM ""MessageSearch_Refresh""(NEW.""MessageId"");
                    RETURN NULL;
                END;
                $$ LANGUAGE plpgsql;");
            migrationBuilder.Sql(@"CREATE TRIGGER ""MessageSearch_Attachment""
                AFTER INSERT OR UPDATE OF ""FileName"" ON ""MessageAttachments""
                FOR EACH ROW EXECUTE FUNCTION ""MessageSearch_OnAttachment""();");

            // Bestand (leer bei einer frischen Datenbank, vollständig bei einer, die schon Nachrichten hat).
            migrationBuilder.Sql(@"INSERT INTO ""MessageSearch"" (""MessageId"", ""ConversationId"", ""Document"")
                SELECT m.""Id"", m.""ConversationId"", to_tsvector('weeoo', m.""Body"" || ' ' || COALESCE(a.""FileName"", ''))
                FROM ""Messages"" m
                LEFT JOIN ""MessageAttachments"" a ON a.""MessageId"" = m.""Id""
                WHERE m.""DeletedAt"" IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS ""MessageSearch_Attachment"" ON ""MessageAttachments"";");
            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS ""MessageSearch_Message"" ON ""Messages"";");
            migrationBuilder.Sql(@"DROP FUNCTION IF EXISTS ""MessageSearch_OnAttachment""();");
            migrationBuilder.Sql(@"DROP FUNCTION IF EXISTS ""MessageSearch_OnMessage""();");
            migrationBuilder.Sql(@"DROP FUNCTION IF EXISTS ""MessageSearch_Refresh""(uuid);");
            migrationBuilder.Sql(@"DROP TABLE IF EXISTS ""MessageSearch"";");
            migrationBuilder.Sql("DROP TEXT SEARCH CONFIGURATION IF EXISTS weeoo;");
        }
    }
}
