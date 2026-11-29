# NCode.Identity.Mail.Smtp

The opt-in SMTP transport of NCode.Identity's outbound mail, which sends each message's MIME form to an SMTP server,
over TLS as `SmtpMailTransportOptions` configures.

## Registration

`builder.AddSmtpMailTransport(configuration)` extends the `IServiceBuilder<MailLibrary>` that `AddMailServices()`
returns. When the `Mail:Smtp` section exists, it registers the SMTP transport in place of the refusing default, bound
strictly and validated as the host starts, and throws when another transport is already registered; without the section
it registers nothing.

## Related Packages

- `NCode.Identity.Mail` is the mail library, and `NCode.Identity.Mail.Mime` builds the MIME form this transport sends.
- `NCode.Identity.Mail.AmazonSes` is the other transport.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1532](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1532-outbound-mail-is-a-port-that-composes-each-queued-message-at-delivery-for-a-replaceable-transport-with-smtp-and-amazon-ses-adapters.md):
  outbound mail is a port that composes each queued message at delivery for a replaceable transport.
- [Email codes](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/email-codes.md)
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
