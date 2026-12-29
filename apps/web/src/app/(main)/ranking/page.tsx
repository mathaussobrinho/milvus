import { AppHeader } from "@/components/shell/AppHeader";
import { AnalystRanking } from "@/components/ranking/AnalystRanking";

export default function RankingPage() {
  return (
    <>
      <AppHeader
        title="Ranking de analistas"
        subtitle="Quem mais resolve, em quanto tempo e com o SLA em dia — no período que você escolher."
      />
      <div className="vh-page flex-1 p-4 sm:p-6">
        <AnalystRanking />
      </div>
    </>
  );
}
