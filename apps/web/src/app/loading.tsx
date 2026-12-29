export default function Loading() {
  return (
    <main
      className="mx-auto w-full max-w-5xl space-y-3 p-6"
      aria-busy="true"
      aria-label="Carregando"
    >
      <div className="vh-skeleton h-10 w-1/3 rounded-xl" />
      <div className="vh-skeleton h-40 rounded-2xl" />
      <div className="vh-skeleton h-10 w-1/2 rounded-xl" />
    </main>
  );
}
