# NCode.Identity.Mail.Mime

The MIME form of NCode.Identity's outbound mail: the `IMimeMessageFactory` that builds a MIME message from a mail
message, and the base on which a MIME transport, such as SMTP or Amazon SES, sends it.

## Registration

On the `IServiceBuilder<MailLibrary>` that `AddMailServices()` returns, `AddMimeMessageFactory()` registers the factory,
and `AddMimeMailTransport<TTransport>(name)` registers a transport that sends MIME as the host's one mail transport. The
SMTP and Amazon SES packages call them for you.

## Related Packages

- `NCode.Identity.Mail` is the mail library this package extends.
- `NCode.Identity.Mail.Smtp` and `NCode.Identity.Mail.AmazonSes` are the MIME transports.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1532](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1532-outbound-mail-is-a-port-that-composes-each-queued-message-at-delivery-for-a-replaceable-transport-with-smtp-and-amazon-ses-adapters.md):
  outbound mail is a port that composes each queued message at delivery for a replaceable transport.
- [Email codes](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/email-codes.md)
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
