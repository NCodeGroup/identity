# NCode.Identity.Mail.Abstractions

The contracts of NCode.Identity's outbound mail: the sender (`IMailSender`), the composer that builds a message from its
model (`IMailComposer`), the transport (`IMailTransport`) and its registration, the message model (`MailMessage`,
`MailAddress`, `MailContent`, `MailAttachment`, `MailHeader`, priority and importance), and the `MailLibrary` marker.

## Registration

The package holds contracts only and registers nothing: `AddMailServices()` from `NCode.Identity.Mail` registers the
sender, and a transport package registers the transport.

## Related Packages

- `NCode.Identity.Mail` is the implementation.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1532](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1532-outbound-mail-is-a-port-that-composes-each-queued-message-at-delivery-for-a-replaceable-transport-with-smtp-and-amazon-ses-adapters.md):
  outbound mail is a port that composes each queued message at delivery for a replaceable transport.
- [Email codes](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/email-codes.md)
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
