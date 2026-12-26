// Proves that the naming scan fails for each kind of breach. Run by tools/test.sh names.
import assert from 'node:assert/strict';
import { readdirSync } from 'node:fs';
import { join, matchesGlob } from 'node:path';
import { test } from 'node:test';
import { exceptions, scan } from './naming-scan.mjs';

const CLIENT = 'web/src/features/requests/RequestPage.tsx';
const SERVER = 'src/ProteoFM.Modules/WorkOrders/WorkOrderService.cs';
const MIGRATION = 'src/ProteoFM.Migrator/Migrations/20270101000000_Sample.cs';
const LOCALE = 'web/src/i18n/locales/tr.json';
const CONTRACT = 'web/src/api/openapi.json';

/** Kind of breach, file, its text, the line and the reason. */
const breaches = [
  ['file name', 'web/src/features/talepler/list.ts', '', 0, 'Turkish word in the path: talepler'],
  ['folder with other letters', 'web/src/ölçüm/list.ts', '', 0, 'the path holds other characters than plain ASCII'],
  ['TypeScript variable', CLIENT, 'const a = 1;\nconst acikTalepler = [];', 2, 'Turkish word: Talepler'],
  ['C# type', SERVER, 'public sealed class IsEmriService;', 1, 'Turkish word: Emri'],
  ['C# method', SERVER, 'void KullaniciEkle() {}', 1, 'Turkish word: Kullanici'],
  ['identifier with Turkish letters', SERVER, 'var ölçü = 1;', 1, 'Turkish word: ölçü'],
  ['comment', SERVER, '// Bu metot onay bekler.', 1, 'Turkish word: onay'],
  ['log text', SERVER, 'LogInformation("Kayıt silindi");', 1, 'Turkish word: Kayıt'],
  ['event field', SERVER, 'new { talep_id = id }', 1, 'Turkish word: talep'],
  ['permission', SERVER, 'Permission.YonetimAyarlari', 1, 'Turkish word: Yonetim'],
  ['fixed text of the interface', CLIENT, '<Button label="Kaydet" />', 1, 'Turkish word: Kaydet'],
  ['technical document', 'docs/architecture.md', '# Genel\n\nVeri tabanı', 3, 'Turkish word: Veri'],
  ['identifier in a test', 'web/src/shell/shell.test.tsx', "const kullanici = 'Ada Yılmaz';", 1, 'Turkish word: kullanici'],
  ['database name', MIGRATION, 'name: "bakim_plani",', 1, 'Turkish word: bakim'],
  ['style of a database name', MIGRATION, '\nname: "WorkOrders",', 2, 'database name is not snake_case: WorkOrders'],
  ['style of a column', MIGRATION, '  dueAt = table.Column<Guid>()', 1, 'database name is not snake_case: dueAt'],
  ['error code', SERVER, 'new RejectedException(RejectionKind.Conflict, "Asset-Taken")', 1, 'code is not lowercase words with dots and _: Asset-Taken'],
  ['event name', SERVER, 'events.Audit("AssetCreated", subject)', 1, 'code is not lowercase words with dots and _: AssetCreated'],
  ['translation key', LOCALE, '{\n  "nav": {\n    "talepler": "Talepler"\n  }\n}', 3, 'key of a text: talepler'],
  ['style of a translation key', LOCALE, '{ "work-orders": "" }', 1, 'key of a text: work-orders'],
  ['style of a JSON field', CONTRACT, '{ "properties": { "due_at": {} } }', 1, 'JSON field is not camelCase: due_at'],
  ['style of an API address', CONTRACT, '{ "paths": { "/api/v1/workOrders": {} } }', 1, 'address is not kebab-case: /api/v1/workOrders'],
  ['old address in the client', CLIENT, 'href="/is-emirleri"', 1, 'old address: /is-emirleri'],
  ['old address with a value', CLIENT, 'href={`/varliklar/${id}/etiket`}', 1, 'old address: /varliklar/${id}/etiket'],
  ['old address on the server', SERVER, 'CreateLink("/davet/kabul", code)', 1, 'old address: /davet/kabul'],
  ['old address in a mail', 'src/ProteoFM.Modules/Mail/account-mails.json', '{ "text": "https://a.test/giris" }', 1, 'old address: /giris'],
  ['old address in a guide', 'docs/user-guides/tr/getting-started.md', 'Adres: /profil', 1, 'old address: /profil'],
  ['old address of a planned page', 'docs/architecture.md', 'See /bulgular.', 1, 'old address: /bulgular'],
];

for (const [kind, file, text, line, reason] of breaches) {
  test(`finds: ${kind}`, () => {
    assert.ok(
      scan(file, text).some((breach) => breach.file === file && breach.line === line && breach.reason === reason),
      JSON.stringify(scan(file, text)),
    );
  });
}

const allowed = [
  ['English code', CLIENT, 'const plan = formatPanel("/profile", "/work-orders/7"); // The adapter saves the total.'],
  ['test data', 'tests/ProteoFM.UnitTests/CsvFileTests.cs', 'Assert.Equal("Çalışma alanı", text);'],
  ['values of a locale', LOCALE, '{ "nav": { "requests": "Talepler" }, "plural_one": "İş" }'],
  ['the owner and the names of languages', 'README.md', 'Tugay İLTUŞ, Türkçe, Français'],
  ['a field of OpenID Connect', CONTRACT, '{ "properties": { "logout_token": {} } }'],
  ['a name that PostgreSQL has cut', MIGRATION, `name: "${'a'.repeat(61)}_",`],
];

for (const [kind, file, text] of allowed) {
  test(`lets pass: ${kind}`, () => assert.deepEqual(scan(file, text), []));
}

test('every exception has a reason and still belongs to a file', () => {
  const files = readdirSync(join(import.meta.dirname, '..'), { recursive: true, encoding: 'utf8' })
    .filter((file) => !file.includes('node_modules'));
  for (const { files: patterns, reason } of exceptions) {
    assert.ok(reason.length > 10);
    for (const pattern of patterns) assert.ok(files.some((file) => matchesGlob(file, pattern)), pattern);
  }
});
