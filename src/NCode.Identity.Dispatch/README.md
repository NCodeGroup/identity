# NCode.Identity.Dispatch

Background jobs for NCode.Identity: the dispatch services and the built-in in-process, self-scheduling job dispatcher,
an in-memory queue drained by hosted workers that run several jobs at once and retry a failed job with exponential
back-off.

## Registration

`services.AddDispatchServices()` returns `IServiceBuilder<DispatchLibrary>` and registers no dispatcher by itself.
`AddInProcessJobDispatcher(options => …)` on that builder registers the in-process adapter as a default, so a deployment
that registered its own `IJobDispatcher` first, for a durable or distributed backend, keeps it.
`AddDispatchJobHandler<TJob, THandler>()` registers the handler of a job type.

## Related Packages

- `NCode.Identity.Dispatch.Abstractions` holds the contracts this package implements.
- `NCode.Identity.Mail` queues each message as a job.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1242](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1242-deferred-work-runs-through-a-replaceable-job-dispatch-port-with-a-concurrent-in-process-default.md):
  deferred work runs through a replaceable job dispatch port with a concurrent in-process default.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
