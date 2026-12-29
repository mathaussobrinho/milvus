/** Linha unica: RAM, disco (tipo/total/livre), CPU, GPU (sem antivirus). */
export function formatHardwareSummaryLine(d: {
  totalRamMb: number | null;
  totalDiskGb: number | null;
  freeDiskGb?: number | null;
  diskSummary?: string | null;
  cpuSummary: string | null;
  gpuSummary: string | null;
}): string {
  const ram =
    d.totalRamMb != null ? `${Math.round(d.totalRamMb / 1024)} GB RAM` : "—";
  const diskParts: string[] = [];
  if (d.diskSummary?.trim()) diskParts.push(d.diskSummary.trim());
  if (d.totalDiskGb != null) diskParts.push(`${d.totalDiskGb} GB`);
  if (d.freeDiskGb != null) diskParts.push(`${d.freeDiskGb} GB livres`);
  const disk = diskParts.length > 0 ? diskParts.join(" · ") : "—";
  const cpu = d.cpuSummary?.trim() || "—";
  const gpu = d.gpuSummary?.trim() || "—";
  return `${ram} · ${disk} · ${cpu} · ${gpu}`;
}

export function formatAntivirusSummary(d: {
  antivirusSummary: string | null;
}): string {
  return d.antivirusSummary?.trim() || "—";
}
