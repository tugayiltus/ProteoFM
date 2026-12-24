# Contributing

The project is in its foundation phase and has no license yet, so it cannot take code from others for now. Reports of
problems are welcome. These are the rules for every change:

1. Write the test first and see it fail.
2. Change only what the task needs. Follow the style around it.
3. Every text of the interface goes into all five files of `web/src/i18n/locales`.
4. After a change of the API run `tools/api-types.sh`; after a change of tables or rights run `tools/reference.sh`.
   Commit the results with the change. Never edit generated files or applied migrations.
5. Each new table needs `tenant_id`, a policy in `src/ProteoFM.Migrator/RowLevelSecurity.cs`, a test for the
   separation of organizations and a line in `docs/reference/database-notes.json`.
6. Record a decision about the architecture as an ADR in `docs/adr`.
7. `tools/verify.sh` has to pass. Do not switch off a rule or a test to get there.
8. No secrets, customer data or copied material. Examples use invented names and the domain `.test`.
