---

# Member 1
# 1. AI Usage and Prompt Documentation

## 1.1 AI Tool Used

- **AI Tool:** ChatGPT
- **Model:** GPT-6
- **Purpose:** Requirements Engineering and Business Analysis.
- **Used By:** Member 1 – Requirements Lead.

## 1.2 Objective of AI Usage

ChatGPT was used to assist in preparing the initial requirements documentation for the PayLink project.

The AI was instructed to analyze the official project brief and help produce:

1. Problem Summary.
2. Stakeholder Identification.
3. 14 User Stories covering FR-1 through FR-14.
4. Acceptance Criteria using the Given/When/Then format.
5. Identification of questions, ambiguities, and potential inconsistencies.

The generated requirements were reviewed against the official assignment brief to ensure that the original business rules, functional requirements, and priorities were preserved.

## 1.3 Prompt Used

The following prompt was provided to ChatGPT along with the official PayLink Year Work Project Student Brief PDF:

```text
Act as a Senior Business Analyst and Requirements
Engineer with experience in software engineering projects.

PROJECT:
We are developing PayLink, a bill-payment and digital
wallet backend system in Egypt.

The system allows customers to pay electricity, water,
mobile top-up, and internet bills using their digital
wallets.

I have attached the official PayLink Year Work Project
Student Brief. Treat this document as the primary source
of truth. Do not invent requirements or change the
specified business rules.

MY ROLE:
I am Member 1 – Requirements Lead.

MY RESPONSIBILITIES:
1. Write the Problem Summary.
2. Identify the Stakeholders.
3. Write 14 User Stories with Acceptance Criteria,
   covering FR-1 through FR-14 from the assignment.
4. Ensure all stories are consistent with the official
   project brief.

IMPORTANT REQUIREMENTS:

A. PROBLEM SUMMARY
- Explain the business problem in your own words.
- Explain what PayLink does.
- Explain its main purpose and scope.
- Identify the main challenges the system must solve.

B. STAKEHOLDERS
- Identify all relevant internal and external stakeholders.
- Explain each stakeholder's role and interest in
  the system.
- Do not confuse stakeholders with software modules.

C. USER STORIES
For each of FR-1 through FR-14, provide:

1. Original FR ID.
2. User Story Title.
3. User Story using this format:
   As a [user],
   I want [goal],
   So that [benefit].
4. Acceptance Criteria using Gherkin:
   Given [initial condition],
   When [action],
   Then [expected result].

Additional rules:
- Write clear, specific and testable criteria.
- Include relevant failure and edge cases.
- Preserve the original requirement's meaning.
- Preserve its original Must/Should/Could priority.
- Do not merge different functional requirements.
- Do not create duplicates.
- Include monetary limits and other business rules
  where relevant.

D. QUESTIONS AND AMBIGUITIES
- Identify unclear or missing information.
- Ask questions that should be discussed with the
  team or instructor.
- Do not silently invent answers.
- Separate confirmed facts from assumptions.
- Suggest possible decisions, but mark them as
  proposed decisions requiring team approval.

CONSTRAINTS:
- Cover only FR-1 through FR-14 because Member 4 is
  responsible for FR-15 through FR-28.
- Do not create the NFR section; Member 4 handles it.
- Do not invent additional system features.
- Follow the official PDF strictly.

OUTPUT FORMAT:
Produce professional Markdown that can be added to
/docs/requirements.md.

Before presenting the final answer:
1. Verify that there are exactly 14 user stories.
2. Verify that all FR IDs from FR-1 to FR-14 exist.
3. Verify every story has Given/When/Then criteria.
4. Identify any inconsistencies with the PDF.
5. Provide a short checklist of items requiring
   human review.

Do not generate implementation code.
```

## 1.4 AI Output Evaluation

The AI-generated content was treated as an initial draft rather than an automatically approved specification.

The following validation activities were performed:

- Checked that all 14 assigned functional requirements were covered.
- Reviewed the acceptance criteria for clarity and testability.
- Compared business rules and monetary limits against the official brief.
- Identified ambiguities requiring discussion with the team or instructor.
- Identified the inconsistency between FR-27 and the payment lifecycle for further clarification.

**Final Responsibility:** Member 1 remains responsible for reviewing, validating, and approving the requirements before they are included in the final project documentation.

---