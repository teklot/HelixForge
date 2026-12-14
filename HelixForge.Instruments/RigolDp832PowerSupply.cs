using System;
using System.Globalization;
using HelixForge;

namespace HelixForge.Instruments;

/// <summary>
/// Rigol DP832 (DP800 series) bench power supply driver over an
/// <see cref="IInstrumentStreamConnection"/>. Uses a device-scoped
/// <see cref="ScpiInstrument"/>; transport setup and response pumping remain the
/// host's responsibility.
/// </summary>
public sealed class RigolDp832PowerSupply : IBenchPowerSupply, IDeviceHealth
{
    private readonly IInstrumentStreamConnection _connection;
    private readonly ScpiInstrument _scpi;
    private readonly RigolDp832Config _config;
    private readonly ITelemetryPublisher? _telemetry;
    private readonly IClock _clock;
    private readonly DeviceHealthTracker _health;
    private readonly string _channel;
    private bool _initialized;
    private bool _disposed;
    private bool _outputEnabled;
    private double _targetVoltage;
    private double _outputVoltage;
    private double _outputCurrent;

    /// <summary>
    /// Creates a DP832 driver over a connection.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="connection">Byte-stream connection to the instrument. The driver owns and disposes it.</param>
    /// <param name="config">Optional driver configuration.</param>
    /// <param name="telemetry">Optional telemetry publisher receiving <c>psu.voltage</c> and <c>psu.current</c>.</param>
    /// <param name="clock">Optional clock used to timestamp telemetry.</param>
    public RigolDp832PowerSupply(
        string deviceId,
        IInstrumentStreamConnection connection,
        RigolDp832Config? config = null,
        ITelemetryPublisher? telemetry = null,
        IClock? clock = null)
    {
        DeviceId = deviceId ?? throw new ArgumentNullException(nameof(deviceId));
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _config = config ?? new RigolDp832Config();
        _config.Validate();
        _telemetry = telemetry;
        _clock = clock ?? new StopwatchClock();
        _health = new DeviceHealthTracker(DeviceId, _clock);
        _scpi = new ScpiInstrument(_connection);
        _channel = "CH" + _config.Channel.ToString(CultureInfo.InvariantCulture);
        _targetVoltage = _config.DefaultVoltage;
    }

    /// <inheritdoc/>
    public string DeviceId { get; }

    /// <inheritdoc/>
    public bool IsInitialized => _initialized;

    /// <inheritdoc/>
    public bool OutputEnabled => _outputEnabled;

    /// <inheritdoc/>
    public double TargetVoltage => _targetVoltage;

    /// <inheritdoc/>
    public double OutputVoltage => _outputVoltage;

    /// <inheritdoc/>
    public double OutputCurrent => _outputCurrent;

    /// <inheritdoc/>
    public double MaxVoltage => _config.MaxVoltage;

    /// <inheritdoc/>
    public double MaxCurrent => _config.MaxCurrent;

    /// <inheritdoc/>
    public DeviceHealthSnapshot Health => _health.Snapshot;

    /// <summary>
    /// Identifies the instrument, resets it, programs the current limit and
    /// initial voltage, and leaves the output disabled.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the device is already initialized or the connection is closed.</exception>
    public void Initialize()
    {
        if (_initialized)
            throw new InvalidOperationException($"Device '{DeviceId}' is already initialized.");
        if (!_connection.IsOpen)
            throw new InvalidOperationException($"Instrument connection for '{DeviceId}' is not open.");

        try
        {
            string identity = _scpi.Query("*IDN?");
            if (string.IsNullOrWhiteSpace(identity))
                throw new InvalidOperationException($"Instrument '{DeviceId}' did not return an identity string.");

            _scpi.Send("*RST");
            _scpi.Send($":OUTP {_channel},OFF");
            _scpi.Send($":CURR {_channel},{Format(_config.CurrentLimit)}");
            _scpi.Send($":VOLT {_channel},{Format(_targetVoltage)}");

            _outputEnabled = false;
            _outputVoltage = 0.0;
            _outputCurrent = 0.0;
            _initialized = true;
            _health.MarkHealthy();
        }
        catch (Exception ex)
        {
            _health.MarkFaulted(ex.Message);
            throw;
        }
    }

    /// <inheritdoc/>
    public void SetOutputEnabled(bool enabled)
    {
        EnsureInitialized();

        try
        {
            _scpi.Send($":OUTP {_channel},{(enabled ? "ON" : "OFF")}");
            _outputEnabled = enabled;
            if (!enabled)
            {
                _outputVoltage = 0.0;
                _outputCurrent = 0.0;
            }

            _health.MarkHealthy();
        }
        catch (Exception ex)
        {
            _health.MarkDegraded(ex.Message);
            throw;
        }
    }

    /// <inheritdoc/>
    public void SetVoltage(double volts)
    {
        EnsureInitialized();

        double target = Clamp(volts, 0.0, _config.MaxVoltage);
        try
        {
            _scpi.Send($":VOLT {_channel},{Format(target)}");
            _targetVoltage = target;
            _health.MarkHealthy();
        }
        catch (Exception ex)
        {
            _health.MarkDegraded(ex.Message);
            throw;
        }
    }

    /// <inheritdoc/>
    public void UpdateClock()
    {
        EnsureInitialized();

        if (!_outputEnabled)
        {
            _outputVoltage = 0.0;
            _outputCurrent = 0.0;
        }
        else
        {
            try
            {
                _outputVoltage = Math.Max(0.0, _scpi.QueryDouble($":MEAS:VOLT? {_channel}"));
                _outputCurrent = Math.Max(0.0, _scpi.QueryDouble($":MEAS:CURR? {_channel}"));
                _health.MarkHealthy();
            }
            catch (Exception ex)
            {
                _health.MarkDegraded(ex.Message);
                throw;
            }
        }

        TimeSpan timestamp = _clock.Elapsed;
        _telemetry?.Publish(DeviceId, "psu.voltage", _outputVoltage, timestamp);
        _telemetry?.Publish(DeviceId, "psu.current", _outputCurrent, timestamp);
    }

    /// <inheritdoc/>
    public bool SelfTest()
    {
        if (_disposed || !_initialized)
            return false;

        try
        {
            string identity = _scpi.Query("*IDN?");
            bool healthy = !string.IsNullOrWhiteSpace(identity);
            if (healthy)
                _health.MarkHealthy();
            else
                _health.MarkDegraded("Empty identity response.");

            return healthy;
        }
        catch (Exception ex)
        {
            _health.MarkDegraded(ex.Message);
            return false;
        }
    }

    private void EnsureInitialized()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(RigolDp832PowerSupply));
        if (!_initialized)
            throw new InvalidOperationException($"Device '{DeviceId}' is not initialized.");
    }

    private static string Format(double value) =>
        value.ToString("0.000", CultureInfo.InvariantCulture);

    private static double Clamp(double value, double min, double max) =>
        value < min ? min : (value > max ? max : value);

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _initialized = false;
        _outputEnabled = false;
        _scpi.Dispose();
        _connection.Dispose();
    }
}
