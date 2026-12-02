// Your page: shows the report in a frame. Put the report anywhere in your own pages the same way.
export default function Home() {
  return (
    <>
      <h1>My app</h1>
      <iframe src="/report" sandbox="" style={{ width: '100%', height: 900, border: '1px solid #ccc' }} />
    </>
  );
}
