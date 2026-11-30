// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Xunit;

namespace NCode.Identity.OpenId.GlobalDirectory.Tests;

public class DirectoryMetricsTests : BaseTests
{
    private const string ExpectedMeterName = "NCode.Identity.OpenId.GlobalDirectory";
    private const string ExpectedCellNameAttribute = "cell.name";

    private ServiceProvider Provider { get; }
    private IMeterFactory MeterFactory { get; }
    private DirectoryMetrics Metrics { get; }

    public DirectoryMetricsTests()
    {
        Provider = new ServiceCollection().AddMetrics().BuildServiceProvider();
        MeterFactory = Provider.GetRequiredService<IMeterFactory>();
        Metrics = new DirectoryMetrics(MeterFactory);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Provider.Dispose();

        base.Dispose(disposing);
    }

    [Fact]
    public void Published_WhenCalled_CountsOneDocumentWithItsKind()
    {
        using var collector = new MetricCollector<long>(
            MeterFactory,
            DirectoryMetrics.MeterName,
            DirectoryMetrics.PublishedCounterName
        );

        Metrics.Published(ReplicatedDocumentKinds.ManagementKeys);

        var snapshot = collector.GetMeasurementSnapshot();
        var measurement = Assert.Single(snapshot);
        Assert.Equal(1, measurement.Value);
        Assert.Equal(
            ReplicatedDocumentKinds.ManagementKeys,
            measurement.Tags["ncode.identity.directory.document.kind"]
        );
        var instrument = collector.Instrument;
        Assert.NotNull(instrument);
        Assert.Equal("ncode.identity.directory.outbox.published", instrument.Name);
        Assert.Equal("{document}", instrument.Unit);
        Assert.Equal(ExpectedMeterName, instrument.Meter.Name);
    }

    [Fact]
    public void ObserveReplica_WhenObserved_ReportsAgeAndSequenceWithTheCellName()
    {
        using var ageCollector = new MetricCollector<double>(
            MeterFactory,
            DirectoryMetrics.MeterName,
            DirectoryMetrics.AgeGaugeName
        );
        using var sequenceCollector = new MetricCollector<long>(
            MeterFactory,
            DirectoryMetrics.MeterName,
            DirectoryMetrics.SequenceGaugeName
        );
        var tag = new KeyValuePair<string, object?>(DirectoryMetrics.CellNameAttribute, "cell-a");
        Metrics.ObserveReplica(
            () => new Measurement<double>(12.5, tag),
            () => new Measurement<long>(42, tag)
        );

        ageCollector.RecordObservableInstruments();
        sequenceCollector.RecordObservableInstruments();

        var ages = ageCollector.GetMeasurementSnapshot();
        var age = Assert.Single(ages);
        Assert.Equal(12.5, age.Value);
        Assert.Equal("cell-a", age.Tags[ExpectedCellNameAttribute]);
        var ageInstrument = ageCollector.Instrument;
        Assert.NotNull(ageInstrument);
        Assert.Equal("ncode.identity.directory.replica.age", ageInstrument.Name);
        Assert.Equal("s", ageInstrument.Unit);
        Assert.Equal(ExpectedMeterName, ageInstrument.Meter.Name);
        var sequences = sequenceCollector.GetMeasurementSnapshot();
        var sequence = Assert.Single(sequences);
        Assert.Equal(42, sequence.Value);
        Assert.Equal("cell-a", sequence.Tags[ExpectedCellNameAttribute]);
        var sequenceInstrument = sequenceCollector.Instrument;
        Assert.NotNull(sequenceInstrument);
        Assert.Equal("ncode.identity.directory.replica.sequence", sequenceInstrument.Name);
        Assert.Equal("{sequence}", sequenceInstrument.Unit);
        Assert.Equal(ExpectedMeterName, sequenceInstrument.Meter.Name);
    }
}
