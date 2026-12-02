import { reportHtml, reportHeaders } from '../../lib/report.js';

export const dynamic = 'force-dynamic';
export const runtime = 'nodejs';

// The report itself. Put your own sign-in check here before the page is returned.
export async function GET() {
  try {
    return new Response(await reportHtml(), { headers: reportHeaders });
  } catch (err) {
    return new Response('The report could not be drawn: ' + err.message, { status: 500, headers: { 'Content-Type': 'text/plain; charset=utf-8' } });
  }
}
