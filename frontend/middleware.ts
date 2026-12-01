// Vercel Routing Middleware: forwards /api/* to the API on the Pi, through Tailscale Funnel.
//
// A vercel.json rewrite cannot add request headers, and the API needs two. By the time a request
// reaches the Pi, X-Forwarded-For only shows a Vercel address, so every user would share one login
// rate-limit bucket. This passes on the client IP Vercel saw, plus a shared secret, because the
// Funnel URL is public and the API must not believe a client IP header from anyone else.
//
// EDGE_SECRET is a Vercel environment variable and must equal PROXY_EDGE_SECRET in the Pi's .env.

export const config = { matcher: "/api/:path*" };

const API_ORIGIN = "https://vaultpi.tail213cb5.ts.net";

export default async function middleware(request: Request): Promise<Response> {
  const secret = process.env.EDGE_SECRET;
  if (!secret) {
    return Response.json({ message: "The API proxy is not configured." }, { status: 502 });
  }

  const headers = new Headers(request.headers);
  headers.delete("host");
  headers.set("X-Edge-Secret", secret);
  // Vercel sets x-vercel-forwarded-for itself; never pass on a client's own X-Edge-Client-Ip.
  const clientIp = request.headers.get("x-vercel-forwarded-for")?.split(",")[0]?.trim();
  if (clientIp) {
    headers.set("X-Edge-Client-Ip", clientIp);
  } else {
    headers.delete("X-Edge-Client-Ip");
  }

  const url = new URL(request.url);
  const hasBody = request.method !== "GET" && request.method !== "HEAD";
  const upstream = await fetch(`${API_ORIGIN}${url.pathname}${url.search}`, {
    method: request.method,
    headers,
    body: hasBody ? await request.arrayBuffer() : undefined,
    // Hand redirects back to the browser rather than following them on the edge.
    redirect: "manual",
  });

  // Rebuild the response rather than returning the fetch result. Vercel treats a middleware response
  // carrying Location specially and dropped the body of a 201 Created (register answered with no JSON).
  // Location only matters on a redirect; the frontend never reads it elsewhere.
  const responseHeaders = new Headers(upstream.headers);
  const isRedirect = upstream.status >= 300 && upstream.status < 400;
  if (!isRedirect) {
    responseHeaders.delete("location");
  }
  // fetch has already decoded the body, so the original encoding and length no longer describe it.
  responseHeaders.delete("content-encoding");
  responseHeaders.delete("content-length");
  const noBody = request.method === "HEAD" || upstream.status === 204 || upstream.status === 304;
  return new Response(noBody ? null : await upstream.arrayBuffer(), {
    status: upstream.status,
    statusText: upstream.statusText,
    headers: responseHeaders,
  });
}
