import { describe, expect, it } from "vitest";
import { detectLanguage, languageFor, languageLabel } from "./code-languages";

describe("code languages", () => {
  it("maps the names extractors and authors use", () => {
    expect(["Jenkinsfile", "groovy", "yml", "YAML", "sh", "console", "Dockerfile", "json", "html"].map(languageFor)).toEqual([
      "groovy", "groovy", "yaml", "yaml", "bash", "bash", "dockerfile", "json", "xml",
    ]);
  });

  it("leaves unknown or missing languages unhighlighted", () => {
    expect([languageFor("cobol"), languageFor(null), languageFor("")]).toEqual([null, null, null]);
  });

  it("labels a block by the name it came with", () => {
    expect([languageLabel("jenkinsfile"), languageLabel("yml"), languageLabel("cobol"), languageLabel(null)]).toEqual(["Jenkinsfile", "YAML", "cobol", "Code"]);
  });
});

describe("detectLanguage", () => {
  it.each([
    ["pipeline {\n  agent any\n  stages { stage('Build') { steps { sh 'mvn verify' } } }\n}", "groovy"],
    ["node {\n  checkout scm\n}", "groovy"],
    ["matrix {\n    axes {\n        axis {\n            name 'PLATFORM'\n            values 'linux', 'windows'\n        }\n    }\n}", "groovy"],
    ["git url: 'https://example.com/project.git', branch: 'main'", "groovy"],
    ["git clone https://example.com/project.git", "bash"],
    ["apiVersion: tekton.dev/v1\nkind: Task\nmetadata:\n  name: build\nspec:\n  steps:\n    - image: alpine", "yaml"],
    ['{ "name": "x", "plugins": ["git"] }', "json"],
    ['<?xml version="1.0"?>\n<project><modelVersion>4.0.0</modelVersion></project>', "xml"],
    ["FROM jenkins/jenkins:lts\nRUN jenkins-plugin-cli --plugins git", "dockerfile"],
    ["$ docker run -p 8080:8080 jenkins/jenkins:lts", "bash"],
    ["kubectl apply -f jenkins.yaml", "bash"],
  ])("%#: %s → %s", (code, expected) => {
    expect(detectLanguage(code)).toBe(expected);
  });

  it.each([
    "Run the job and wait for it to finish.",
    "def x = 1",
    "name: only one line of something",
    "{ not json",
  ])("leaves unclear code plain: %s", (code) => {
    expect(detectLanguage(code)).toBeNull();
  });
});
