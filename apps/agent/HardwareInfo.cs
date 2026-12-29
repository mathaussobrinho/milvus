using System.Management;
using Microsoft.Win32;

namespace VisoHelp.Agent;

/// <summary>
/// Inventario via WMI. O Worker corre em threadpool (MTA); WMI/COM costuma exigir STA,
/// por isso a recolha completa corre numa unica thread STA (evita CPU/GPU vazios).
/// </summary>
internal static class HardwareInfo
{
    internal readonly record struct SyncSnapshot(
        long? TotalRamMb,
        int? TotalDiskGb,
        string AntivirusSummary,
        string? CpuSummary,
        string? GpuSummary,
        DateTimeOffset? LastOsBootAt,
        int? CpuTempC,
        int? FreeDiskGb = null,
        string? DiskSummary = null,
        string? OperatingSystem = null);

    /// <summary>Recolhe RAM, disco, AV, CPU, GPU e boot numa thread STA.</summary>
    public static SyncSnapshot CollectForSync()
    {
        SyncSnapshot? result = null;
        var t = new Thread(() =>
        {
            try
            {
                var ram = QueryTotalRamMb();
                var (disk, freeDisk) = QuerySystemDiskGb();
                var diskSummary = QueryDiskSummary(disk);
                var av = QueryAntivirusSummary();
                var cpu = QueryCpuFromWmi();
                if (string.IsNullOrWhiteSpace(cpu))
                {
                    Thread.Sleep(200);
                    cpu = QueryCpuFromWmi();
                }
                if (string.IsNullOrWhiteSpace(cpu))
                    cpu = QueryCpuFromRegistry();
                var gpu = QueryGpuSummary();
                var (boot, os) = QueryOsInfo();
                var tempC = QueryCpuTempC();
                result = new SyncSnapshot(ram, disk, av, cpu, gpu, boot, tempC, freeDisk, diskSummary, os);
            }
            catch
            {
                /* ignore */
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
        if (!t.Join(TimeSpan.FromSeconds(45)))
            return new SyncSnapshot(null, null, "Indisponivel", null, null, null, null);

        return result ?? new SyncSnapshot(null, null, "Indisponivel", null, null, null, null);
    }

    private static long? QueryTotalRamMb()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem");
            foreach (ManagementObject o in searcher.Get())
            {
                try
                {
                    if (o["TotalPhysicalMemory"] is ulong bytes)
                        return (long)(bytes / (1024UL * 1024UL));
                }
                finally
                {
                    o.Dispose();
                }
            }
        }
        catch
        {
            /* ignore */
        }

        return null;
    }

    private static (int? TotalGb, int? FreeGb) QuerySystemDiskGb()
    {
        try
        {
            var sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
            var root = Path.GetPathRoot(sys) ?? "C:\\";
            var letter = root.TrimEnd('\\', '/');
            if (string.IsNullOrEmpty(letter))
                letter = "C:";
            using var searcher = new ManagementObjectSearcher(
                $"SELECT Size, FreeSpace FROM Win32_LogicalDisk WHERE DeviceID='{letter.Replace("'", "''")}'");
            foreach (ManagementObject o in searcher.Get())
            {
                try
                {
                    int? total = o["Size"] is ulong size
                        ? (int)(size / (1024UL * 1024UL * 1024UL)) : null;
                    int? free = o["FreeSpace"] is ulong freeBytes
                        ? (int)(freeBytes / (1024UL * 1024UL * 1024UL)) : null;
                    return (total, free);
                }
                finally
                {
                    o.Dispose();
                }
            }
        }
        catch
        {
            /* ignore */
        }

        return (null, null);
    }

    /// <summary>
    /// Tipo (HD/SSD/NVMe) e modelo do disco físico. MSFT_PhysicalDisk
    /// (root\Microsoft\Windows\Storage) expõe MediaType/BusType; escolhe o
    /// disco de tamanho mais próximo do volume do sistema. Fallback:
    /// Win32_DiskDrive (modelo, sem tipo confiável).
    /// </summary>
    private static string? QueryDiskSummary(int? systemDiskGb)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"root\Microsoft\Windows\Storage",
                "SELECT FriendlyName, MediaType, BusType, Size FROM MSFT_PhysicalDisk");
            string? best = null;
            var bestDiff = long.MaxValue;
            foreach (ManagementObject o in searcher.Get())
            {
                try
                {
                    var name = o["FriendlyName"]?.ToString()?.Trim();
                    var media = Convert.ToInt32(o["MediaType"] ?? 0); // 3=HDD 4=SSD 5=SCM
                    var bus = Convert.ToInt32(o["BusType"] ?? 0);     // 17=NVMe 11=SATA 7=USB
                    var kind = media switch
                    {
                        4 when bus == 17 => "SSD NVMe",
                        4 => "SSD",
                        3 => "HD",
                        5 => "SSD (SCM)",
                        _ => bus == 17 ? "SSD NVMe" : "Disco"
                    };
                    var label = string.IsNullOrWhiteSpace(name) ? kind : $"{kind} · {name}";
                    if (systemDiskGb is { } sysGb && o["Size"] is ulong sizeBytes)
                    {
                        var sizeGb = (long)(sizeBytes / (1024UL * 1024UL * 1024UL));
                        var diff = Math.Abs(sizeGb - sysGb);
                        if (diff < bestDiff)
                        {
                            bestDiff = diff;
                            best = label;
                        }
                    }
                    else
                    {
                        best ??= label;
                    }
                }
                finally
                {
                    o.Dispose();
                }
            }
            if (!string.IsNullOrWhiteSpace(best))
                return best;
        }
        catch
        {
            /* ignore */
        }

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Model FROM Win32_DiskDrive WHERE MediaType LIKE '%fixed%'");
            foreach (ManagementObject o in searcher.Get())
            {
                try
                {
                    var model = o["Model"]?.ToString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(model))
                        return model;
                }
                finally
                {
                    o.Dispose();
                }
            }
        }
        catch
        {
            /* ignore */
        }

        return null;
    }

    private static string QueryAntivirusSummary()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct");
            var names = new List<string>();
            foreach (ManagementObject o in searcher.Get())
            {
                try
                {
                    var dn = o["displayName"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(dn))
                    {
                        // productState: byte do meio 0x10/0x11 = ativo;
                        // byte baixo 0x10 = definições desatualizadas.
                        var state = Convert.ToInt32(o["productState"] ?? 0);
                        var active = ((state >> 8) & 0xFF) is 0x10 or 0x11;
                        var outdated = (state & 0xFF) == 0x10;
                        var status = !active ? "desativado"
                            : outdated ? "ativo, desatualizado" : "ativo";
                        names.Add($"{dn.Trim()} ({status})");
                    }
                }
                finally
                {
                    o.Dispose();
                }
            }

            return names.Count > 0 ? string.Join(", ", names.Distinct()) : "Nao detectado";
        }
        catch
        {
            return "Indisponivel";
        }
    }

    private static string? QueryCpuFromWmi()
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\cimv2");
            scope.Connect();
            var query = new ObjectQuery("SELECT Name, Manufacturer FROM Win32_Processor");
            using var searcher = new ManagementObjectSearcher(scope, query);
            foreach (ManagementObject o in searcher.Get())
            {
                try
                {
                    var name = o["Name"]?.ToString()?.Trim();
                    if (string.IsNullOrEmpty(name))
                        name = o["Manufacturer"]?.ToString()?.Trim();
                    if (!string.IsNullOrEmpty(name))
                        return name;
                }
                finally
                {
                    o.Dispose();
                }
            }
        }
        catch
        {
            /* ignore */
        }

        return null;
    }

    private static string? QueryCpuFromRegistry()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = baseKey.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
                var v = key?.GetValue("ProcessorNameString") as string;
                if (!string.IsNullOrWhiteSpace(v))
                    return v.Trim();
            }
            catch
            {
                /* ignore */
            }
        }

        return null;
    }

    private static string? QueryGpuSummary()
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\cimv2");
            scope.Connect();
            var query = new ObjectQuery("SELECT Name, VideoProcessor, Description FROM Win32_VideoController");
            using var searcher = new ManagementObjectSearcher(scope, query);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string? basicFallback = null;
            foreach (ManagementObject o in searcher.Get())
            {
                try
                {
                    var name = o["Name"]?.ToString()?.Trim();
                    if (string.IsNullOrEmpty(name))
                        name = o["VideoProcessor"]?.ToString()?.Trim();
                    if (string.IsNullOrEmpty(name))
                        name = o["Description"]?.ToString()?.Trim();
                    if (string.IsNullOrEmpty(name))
                        continue;
                    if (name.Contains("Microsoft Basic Render Driver", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Microsoft Basic Display", StringComparison.OrdinalIgnoreCase))
                    {
                        basicFallback ??= name;
                        continue;
                    }

                    names.Add(name);
                }
                finally
                {
                    o.Dispose();
                }
            }

            if (names.Count > 0)
                return string.Join(" · ", names);

            return basicFallback;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Temperatura aproximada (ACPI/WMI). Muitos desktops nao expoem sensores; retorna null.
    /// ACPI devolve CurrentTemperature em decimos de Kelvin (ex.: UInt16). Antes so aceitavamos int.
    /// </summary>
    private static int? TryConvertAcpiThermalTenthsKelvinToC(object? raw)
    {
        if (raw is null)
            return null;
        double tenths;
        try
        {
            tenths = raw switch
            {
                ushort u => u,
                short s => s,
                uint ui => ui,
                int i => i,
                long l => l,
                ulong ul => ul,
                byte b => b,
                _ => Convert.ToDouble(raw, System.Globalization.CultureInfo.InvariantCulture)
            };
        }
        catch
        {
            return null;
        }

        if (tenths <= 0)
            return null;
        var kelvin = tenths / 10.0;
        var c = (int)Math.Round(kelvin - 273.15);
        if (c >= -40 && c <= 120)
            return c;
        return null;
    }

    private static int? QueryCpuTempC()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            int? hottest = null;
            foreach (ManagementObject o in searcher.Get())
            {
                try
                {
                    var c = TryConvertAcpiThermalTenthsKelvinToC(o["CurrentTemperature"]);
                    if (c.HasValue && (hottest is null || c > hottest))
                        hottest = c;
                }
                finally
                {
                    o.Dispose();
                }
            }
            return hottest;
        }
        catch
        {
            /* ignore */
        }

        return null;
    }

    private static (DateTimeOffset? Boot, string? Os) QueryOsInfo()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Caption, Version, BuildNumber, LastBootUpTime FROM Win32_OperatingSystem");
            foreach (ManagementObject o in searcher.Get())
            {
                try
                {
                    DateTimeOffset? boot = o["LastBootUpTime"] switch
                    {
                        string s => new DateTimeOffset(ManagementDateTimeConverter.ToDateTime(s)),
                        DateTime dt => new DateTimeOffset(dt),
                        DateTimeOffset dto => dto,
                        _ => null
                    };
                    var caption = o["Caption"]?.ToString()?.Trim();
                    var build = o["BuildNumber"]?.ToString()?.Trim();
                    var os = string.IsNullOrWhiteSpace(caption) ? null
                        : string.IsNullOrWhiteSpace(build) ? caption
                        : $"{caption} (build {build})";
                    return (boot, os);
                }
                finally
                {
                    o.Dispose();
                }
            }
        }
        catch
        {
            /* ignore */
        }

        return (null, null);
    }
}
