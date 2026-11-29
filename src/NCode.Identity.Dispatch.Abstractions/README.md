# NCode.Identity.Dispatch.Abstractions

The contracts of NCode.Identity's background jobs: the job dispatcher port (`IJobDispatcher`), the job (`IDispatchJob`)
and its handler, the dispatch context and options, and the `DispatchLibrary` marker. A durable or distributed backend
implements `IJobDispatcher`.

## Registration

The package holds contracts only and registers nothing: `AddDispatchServices()` from `NCode.Identity.Dispatch` mints the
marker, and `AddInProcessJobDispatcher()` registers the default dispatcher.

## Related Packages

- `NCode.Identity.Dispatch` is the implementation, with the in-process dispatcher.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1242](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1242-deferred-work-runs-through-a-replaceable-job-dispatch-port-with-a-concurrent-in-process-default.md):
  deferred work runs through a replaceable job dispatch port.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
