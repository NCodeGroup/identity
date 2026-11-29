# NCode.Identity.Events

The event publisher of NCode.Identity: it delivers each published event to its registered handlers, in their priority
order, inline or on a background worker, and isolates a failing handler from the publisher and the other handlers. Its
built-in subscribers log, count and trace each event and log each audit event.

## Registration

`services.AddEventServices()` registers the default `IEventPublisher` and the built-in subscribers and returns
`IServiceBuilder<EventsLibrary>`. On that builder, `AddEventHandler<TEvent, THandler>()` registers a subscriber, and
`AddBackgroundEventDelivery()` invokes the handlers that support background delivery on a background worker instead of
on the publishing path.

## Related Packages

- `NCode.Identity.Events.Abstractions` holds the contracts this package implements.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1047](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1047-observation-is-a-fault-isolated-event-seam-that-audit-specializes-and-protocol-errors-reach-once.md):
  observation is a fault-isolated event seam that audit specializes.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
