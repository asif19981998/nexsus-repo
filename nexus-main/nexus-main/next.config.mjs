/** @type {import('next').NextConfig} */
const nextConfig = {
  allowedDevOrigins: ["192.168.0.153"],
  // An institution has one account now, so its accounts page is gone. Its batches moved into the programme screens; older notifications still link to the old pages.
  async redirects() {
    return [
      { source: "/institution-accounts", destination: "/dashboard", permanent: false },
      { source: "/batches", destination: "/dashboard", permanent: false },
      { source: "/batches/:module(internship|softskill)/:id", destination: "/:module/manage/batches/:id", permanent: false },
    ];
  },
};

export default nextConfig;
