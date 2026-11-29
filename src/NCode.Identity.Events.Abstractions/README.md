# NCode.Identity.Events.Abstractions

The contracts of NCode.Identity's events: the event (`IEvent`) and its publisher (`IEventPublisher`), handler priority
and background delivery, metric attributes, the background event queue, and the audit event model (`AuditEvent`,
`ResourceChangeAuditEvent`, the actor, request, resource and outcome, and `AuditRecordWriter`), with the `EventsLibrary`
marker.

## Registration

The package holds contracts only and registers nothing: `AddEventServices()` from `NCode.Identity.Events` registers
their implementations. A package publishes an event or subscribes to one through these contracts alone.

## Related Packages

- `NCode.Identity.Events` is the implementation.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1047](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1047-observation-is-a-fault-isolated-event-seam-that-audit-specializes-and-protocol-errors-reach-once.md):
  observation is a fault-isolated event seam that audit specializes.
- [ADR-1283](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1283-audit-records-are-cloudtrail-shaped-json-with-an-indexable-envelope.md):
  audit records are CloudTrail-shaped JSON with an indexable envelope.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
