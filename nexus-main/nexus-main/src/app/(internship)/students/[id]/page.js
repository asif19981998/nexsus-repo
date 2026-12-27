"use client";

import { Suspense, useState } from "react";
import Link from "next/link";
import { useParams, useSearchParams } from "next/navigation";
import { Button, ErrorState, PageHeader, Tab, TabList, TabPanel, Tabs } from "@/components/ui";
import { LuxuryLoader } from "@/components/brand/LuxuryLoader";
import { ActingStudent } from "@/components/domain/ActingStudent";
import { NoAccess } from "@/components/layout/InternshipShell";
import { useApiQuery, useSession } from "@/hooks/useApi";
import { P } from "@/lib/internshipPermissions";
import { InternshipProgramme } from "../../internship/programme/_components/InternshipProgramme";
import { SoftSkillProgramme } from "../../softskill/programme/_components/SoftSkillProgramme";
import { StudentModal } from "../_components/StudentModal";

export default function StudentPage() {
  const { id } = useParams();
  const { can } = useSession();
  if (!can(P.institutionAct) || !can(P.institutionStudents)) return <NoAccess what="this student's programmes" />;
  // useSearchParams needs a Suspense boundary in this Next.js version.
  return (
    <Suspense fallback={null}>
      <StudentProgrammes key={id} id={id} />
    </Suspense>
  );
}

/** One of the institution's students with the same programme screens the student has, so the institution can do the student's part. */
function StudentProgrammes({ id }) {
  const student = useApiQuery(`/institution/students/${id}`);
  const [tab, setTab] = useState(useSearchParams().get("programme") === "softskill" ? "softskill" : "internship");
  const [documents, setDocuments] = useState(false);
  // Education and documents decide eligibility, so the screens load again after they change.
  const [version, setVersion] = useState(0);
  const back = (
    <Link href="/students" className="text-sm font-medium text-nexus-700 hover:underline dark:text-nexus-300">
      ← All students
    </Link>
  );

  if (student.error)
    return (
      <div className="space-y-4">
        {back}
        <ErrorState title="Could not load the student" description={student.error.message} action={<Button onClick={student.reload}>Try again</Button>} />
      </div>
    );
  if (!student.data) return <LuxuryLoader variant="compact" label="Loading the student" />;

  return (
    <div className="space-y-4">
      <PageHeader
        breadcrumbs={back}
        title={student.data.fullName}
        description="Apply, request leave and submit reports for this student. The student is told about everything you do here and can still do it themselves."
        actions={
          <Button variant="outline" className="whitespace-nowrap" onClick={() => setDocuments(true)}>
            Education &amp; documents
          </Button>
        }
      />
      <ActingStudent id={id} onDocuments={() => setDocuments(true)}>
        <Tabs value={tab} onChange={setTab}>
          <TabList>
            <Tab value="internship">UGC Internship</Tab>
            <Tab value="softskill">Soft Skill Training</Tab>
          </TabList>
          <TabPanel value="internship">
            <InternshipProgramme key={version} />
          </TabPanel>
          <TabPanel value="softskill">
            <SoftSkillProgramme key={version} />
          </TabPanel>
        </Tabs>
      </ActingStudent>
      {documents ? <StudentModal id={id} onClose={() => setDocuments(false)} onChanged={() => setVersion((v) => v + 1)} /> : null}
    </div>
  );
}
