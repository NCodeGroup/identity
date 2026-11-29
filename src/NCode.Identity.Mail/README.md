# NCode.Identity.Mail

Outbound mail for NCode.Identity: the sender queues each message's model as a background job, and every delivery attempt
composes the message from the model through its registered composer and hands it to the host's one mail transport. Until
a transport is registered, the default refuses every message.

## Registration

`services.AddMailServices()` registers the sender, the composer registry, the delivery job and the refusing transport,
and returns `IServiceBuilder<MailLibrary>`, which the transport packages extend. The job dispatcher delivers the queued
messages, so a host also registers `AddDispatchServices()` and a dispatcher.

## Related Packages

- `NCode.Identity.Mail.Abstractions` holds the contracts this package implements.
- `NCode.Identity.Mail.Smtp` and `NCode.Identity.Mail.AmazonSes` are the transports, over the MIME form of
  `NCode.Identity.Mail.Mime`.
- `NCode.Identity.Dispatch` runs the delivery job.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1532](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1532-outbound-mail-is-a-port-that-composes-each-queued-message-at-delivery-for-a-replaceable-transport-with-smtp-and-amazon-ses-adapters.md):
  outbound mail is a port that composes each queued message at delivery for a replaceable transport.
- [Email codes](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/email-codes.md)
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
