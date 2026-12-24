# ADR-0009: Mail over SMTP from the worker

**Date**: 2026-12-24
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Password reset and confirmation need mail. A slow mail server must not slow down requests, and links in mail sign people in.

## Decision

The API writes an event. The worker writes the text in the language of the person and sends it with MailKit over SMTP. The event holds no link and no token; the worker creates the signed link when it sends. Development uses Mailpit, which keeps every message and is reachable from the same machine only.

Implemented in `a79be26`.

## Alternatives Considered

### Alternative 1: `System.Net.Mail.SmtpClient`
- **Pros**: Part of .NET
- **Cons**: Microsoft advises against it for new code
- **Why not**: No modern authentication

### Alternative 2: The interface of a mail service
- **Pros**: Delivery reports
- **Cons**: Ties every installation to one company
- **Why not**: Customers use their own mail server

## Consequences

### Positive
- Requests do not wait for mail.
- The database holds no usable link.

### Negative
- Mail that cannot be delivered is known only when the server refuses it at once.

### Risks
- Sending through a real server with TLS has not been tested. Mailpit accepts everything.

## Verification

- Integration tests read the messages; the deployment test follows a reset link in both browsers.
