import { PageSkeleton } from "@/components/states/skeletons";

export default function Loading() {
  return <PageSkeleton label="Loading the dashboard" rows={6} />;
}
