# Troubleshooting for server operators

People who use ProteoFM find help in the guide of their language. This page is for whoever runs the server.

| What you see | Cause and remedy |
| --- | --- |
| The browser warns about the certificate | The installation has its own certificate authority. Import the output of `tools/server.sh certificate`, or set a public host name in `deploy/.secrets/settings.env`. |
| `start` reports a used port | Another program uses it. Change the ports in `deploy/.secrets/settings.env` and start again. |
| No mail arrives | In development mails stay in the mailbox at `http://127.0.0.1:8025`. Otherwise check the mail settings and run `tools/server.sh migrator dead-letters`. |
| Mails were given up after a long outage | Correct the cause, then run `tools/server.sh migrator retry-dead-letters`. |
| A provider test says that the address is not approved | Add the host to the approved hosts in `deploy/.secrets/settings.env` and restart. |
| A mail domain stays unverified | Check that it belongs to the organization, then use `tools/server.sh migrator verify-domain`. |
| Something else | `tools/server.sh compose ps` shows the state, `tools/server.sh compose logs api worker` the logs. A trace id from an error message finds the matching lines. |
