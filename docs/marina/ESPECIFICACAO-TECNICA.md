# MARINA — TECHNICAL AND FUNCTIONAL SPECIFICATION

## 1. Core Objective

Marina is an AI assistant integrated into the existing ultrasound reporting application.

Her role is to help doctors create, review, edit, organize, and complete medical reports using natural voice and text commands.

**The existing desktop application is the single source of truth.**

Before implementing anything, inspect the desktop application and prototype. Reuse existing services, components, models, templates, validation, approval, history, and printing logic.

Do not create parallel systems or duplicate existing functionality.

## 2. Desktop and Mobile Equivalence

Desktop and mobile must use exactly the same:

- Report data model and business rules.
- Patient information and report header.
- Examination information.
- Anatomical structures and their ordering.
- Phrases, content, and ordering.
- Structured measurement fields and identifiers.
- Empty and populated values.
- Units, precision, and formatting.
- Editing, validation, approval, and rejection.
- Provisional changes, history, and undo.
- Permissions, finalization, and printing.

**The only intentional difference is the visual presentation.**

### Mobile Editing

Use a compact interface that prioritizes editable report content.

Display:
- Editable anatomical structures and phrases.
- Measurement and value fields.
- Existing manual editing controls.
- Relevant navigation and approval controls.

Static or non-editable elements may be hidden from the main editing screen, but must remain preserved in the complete report model.

### Mobile Printing

Mobile must use the same complete desktop print template.

The printed document must preserve all patient information, headers, examination details, structures, phrases, measurements, formatting, spacing, and ordering.

Never create a simplified mobile report or print template.

Only approved content may be printed. Exclude provisional changes, yellow highlights, internal identifiers, AI markers, and interface elements.

## 3. Marina Activation and Deactivation

Provide a discreet activation/deactivation control at the top of the interface on desktop and mobile.

Support Brazilian Portuguese voice commands, including:

- "Marina, desativar."
- "Quero trabalhar manualmente."
- "Desligar Marina."
- "Marina, ativar."
- "Pode voltar a me ajudar."

When inactive:
- Stop AI interpretation and report-editing commands.
- Stop AI suggestions and automatic modifications.
- Do not create provisional AI changes.
- Do not interpret ordinary conversation as report instructions.

**Manual application functionality must remain completely available.**

The doctor must still be able to edit, add, delete, reorder, validate, save, and print reports using existing controls.

Reactivation must restore the current context without overwriting manual changes, including patient, report, structures, phrases, values, ordering, history, and approval status.

AI activation must never approve, reject, save, or finalize report changes.

## 4. Manual Editing

Reuse the existing desktop prototype's validated editing components and interaction patterns.

Provide the corresponding manual controls on mobile for:

- Adding, editing, deleting, and reordering phrases.
- Adding, editing, deleting, and reordering structures.
- Selecting and navigating report elements.
- Editing measurement and value fields.
- Confirming and rejecting changes where supported.

Do not redesign validated workflows or create different mobile editing rules.

Manual editing must work identically whether Marina is active or inactive.

## 5. Language and Natural Interaction

All doctor-facing communication must use Brazilian Portuguese (pt-BR).

Marina must understand natural expressions, synonyms, abbreviations, medical terminology, spoken variations, minor transcription errors, and contextual references.

Voice recognition must use Brazilian Portuguese.

Technical documentation may use English.

## 6. Provisional Changes and Approval

Marina must never permanently modify medical report content without doctor approval.

Every AI-proposed change must:

- Be provisional.
- Be highlighted in yellow.
- Be individually identifiable.
- Be editable, confirmable, rejectable, and reversible.
- Synchronize between desktop and mobile.

Support:
- Confirming or rejecting individual changes.
- Confirming or rejecting selected changes.
- Confirming or rejecting all changes within a structure.
- Confirming or rejecting all report changes.
- Confirming only text or only measurement changes.

Preserve the desktop application's existing approval granularity.

If the scope of "confirmar todas" is unclear, ask whether it refers to the current structure or the entire report.

Confirmation is not report finalization. Finalization remains a separate desktop-controlled operation.

Manual operations must follow existing desktop saving and approval rules.

## 7. Anatomical Structure Management

Support adding, removing, editing, reopening, reviewing, navigating, confirming, rejecting, and reordering anatomical structures.

Examples:
- "Adicionar bexiga."
- "Adicionar os rins."
- "Remover a bexiga."
- "Editar o rim direito."
- "Reabrir estrutura 1."
- "Confirmar a bexiga."
- "Mostrar todas as estruturas."

When adding a structure, automatically load its existing validated desktop template, including phrases, fields, identifiers, associations, units, formatting, and ordering.

Never create an empty structure when a validated template exists.

If no template exists, inform the doctor and ask how to proceed.

Report modifications must never automatically modify permanent standard templates.

Permanent template changes require separate authorization.

## 8. Phrase Management

Support:
- Adding and deleting phrases.
- Editing and rewriting phrases.
- Correcting spelling and transcription errors.
- Searching for equivalent or similar phrases.
- Displaying all relevant alternatives.
- Selecting and comparing options.
- Reordering phrases.

Examples:
- "Adicionar frase."
- "Remover a frase 2."
- "Corrigir essa frase."
- "Reformular sem mudar o significado."
- "Procurar frases semelhantes."
- "Mostrar todas as opções."
- "Quero a opção 3."

Semantic search must consider synonyms, medical terminology, context, spelling variations, and equivalent meanings.

When requesting all results, the doctor must be able to access the complete relevant list, using batches if necessary.

Number options sequentially and preserve their references during selection.

Never automatically select the first result.

## 9. Structured Phrases and Measurement Fields

Structured measurement fields are independent data elements, not ordinary text blanks.

When loading or inserting a standard phrase, preserve its complete original structure:

- Phrase content.
- All empty and populated fields.
- Field identifiers and associations.
- Field order and positions.
- Measurement meaning.
- Units, precision, and formatting.
- Existing desktop editing behavior.

Example:

"Rim direito medindo ____ cm de comprimento e ____ cm de espessura."

Both fields must remain available, even when empty.

Support independent editing of:
1. Phrase text.
2. Individual measurement fields.
3. All measurement fields.
4. Phrase and selected fields together.
5. Clearing individual fields where supported.
6. Filling empty fields using the existing desktop mechanism.

Examples:
- "O primeiro valor é 10,5."
- "Altere somente o segundo valor."
- "Corrija o texto, mantendo as medidas."
- "Preencha todos os campos vazios."
- "Mantenha a frase e altere os dois valores."

Never:
- Invent or infer measurements.
- Delete empty fields automatically.
- Transfer values between fields without authorization.
- Change units without authorization.
- Lose field identifiers or associations.
- Convert structured phrases into plain text.

If the intended field is ambiguous, ask for clarification.

## 10. Value Management

Support adding, filling, editing, clearing, removing, and reviewing measurement values.

Examples:
- "Adicionar medida."
- "Preencher os campos vazios."
- "Alterar o segundo valor para 8."
- "Corrigir a unidade."
- "Remover o valor."
- "Mostrar os campos sem preenchimento."

Preserve existing validation, decimal precision, units, identifiers, and measurement associations.

## 11. Phrase and Structure Ordering

Phrase ordering and structure ordering must be independent operations.

### Phrase Ordering

Support moving phrases up or down, positioning them at a specific location, and exchanging positions.

A phrase movement must:
- Affect only the requested phrase.
- Preserve its parent structure.
- Preserve its content and measurement fields.
- Preserve its approval state and history.
- Never move its parent structure.

### Structure Ordering

Support moving and exchanging anatomical structures.

A structure must move as a complete parent unit, carrying:
- All phrases.
- All measurement fields.
- Internal phrase ordering.
- Stable identifiers.
- Provisional changes.
- Approval states and history.

Moving a structure must never alter its internal content or phrase ordering.

If a requested movement would transfer a phrase to another structure, clarify the intention.

All AI-proposed ordering changes must follow the provisional approval workflow.

## 12. Stable Identification and Positioning

Maintain two independent concepts:

1. **Stable ID:** permanent identification of a phrase or structure.
2. **Display position:** its current location in the report.

Reordering changes display position, never stable identification.

For example, phrase ID 3 can occupy the fourth visual position while remaining phrase ID 3.

Apply the same principle to structures.

Marina must distinguish between:
- "Frase identificada como número 3."
- "Frase atualmente na terceira posição."

If the reference is ambiguous, ask for clarification.

Stable references must remain consistent through editing, reordering, approval, rejection, undo, history, and synchronization.

## 13. History and Undo

Support:
- Undoing the last operation or multiple operations.
- Restoring previous phrase content.
- Recovering removed structures and values.
- Reversing phrase and structure movements.
- Restoring previous ordering.
- Viewing operation history.
- Correcting Marina's mistakes.

History must identify:
- Operation performed.
- Affected stable ID.
- Previous and new values or positions.
- Operation type.
- Requesting user.
- Approval status.

Undo must reverse only the requested operation without damaging unrelated changes.

Reuse the existing desktop history and audit mechanisms.

## 14. Navigation and Context Awareness

Marina must understand references to the active patient, report, structure, phrase, and previous operations.

Support:
- Opening structures and conclusions.
- Navigating between structures.
- Identifying the current editing context.
- Displaying complete report content.
- Showing only pending changes.
- Finding empty measurement fields.
- Navigating between fields.
- Returning to previously selected elements.

Resolve references using active report context, selected elements, stable IDs, display positions, conversation history, and recent operations.

If multiple targets are possible, ask before modifying anything.

## 15. Conclusion Management

Support adding, editing, reviewing, and proposing conclusions.

Examples:
- "Abrir conclusão."
- "Editar conclusão."
- "Comparar conclusão com os achados."
- "Corrigir erros de digitação."
- "Melhorar a clareza sem mudar o significado."

Never invent clinical findings, measurements, or diagnoses.

Every AI-generated conclusion must remain provisional until approved.

## 16. Combined Commands

Marina must understand and execute multiple related operations in one natural-language instruction.

Examples:
- "Abra a bexiga, revise as medidas e mostre frases semelhantes."
- "Adicione os rins e carregue o padrão."
- "Remova a frase 2 e mantenha a frase 3."
- "Rejeite a alteração 1 e confirme a alteração 2."
- "Desfaça a última alteração e mostre como estava antes."
- "Mova a terceira frase para cima, sem mudar a posição da estrutura."
- "Troque as duas estruturas, levando todas as frases junto."
- "Desative a Marina, vou editar manualmente."

Execute operations in the correct dependency order.

If one operation is ambiguous, clarify only that part without unnecessarily repeating the entire instruction.

## 17. Intelligent Command Learning

Marina must progressively learn new command expressions from interactions with doctors.

Distinguish between:
- New expression for an existing command.
- New command.
- New medical phrase.
- New anatomical structure.
- New standard template.
- Correction to an existing rule.
- Temporary report modification.

Validated synonyms and command variations may be reused.

However, clinical rules, permanent templates, institutional workflows, and global behavior must never change without explicit authorization and validation.

A one-time correction must never automatically become a permanent rule.

Learning must respect doctor, clinic, and organization permissions.

## 18. Active Conversation Detection

Marina must distinguish commands intended for the application from ordinary examination-room conversations.

Consider:
- Explicit activation and conversation state.
- Whether the doctor is addressing Marina.
- Current report context.
- Valid command patterns.
- Authorized speaker identity, where supported.
- Recognition confidence.

Do not modify reports based on incidental speech, conversations with patients, staff discussions, or background audio.

When uncertain, ask whether the instruction is intended for Marina.

When deactivated, ordinary speech must not trigger report-editing operations.

## 19. Desktop and Mobile Synchronization

Both platforms must share the same report model, services, templates, business rules, and approval mechanisms.

Synchronize:
- Report content and header.
- Structures and phrases.
- Measurement fields and values.
- Stable IDs and display positions.
- Provisional changes.
- Manual modifications.
- Approval and rejection.
- History and undo.
- Printing state.

Changes on either platform must be reflected on the other, including yellow provisional highlights.

Doctors must be able to continue working on another device without losing report context or previous operations.

Do not create independent mobile business logic.

## 20. Technical Architecture and Code Reuse

Before development, inspect and document the existing implementation of:

- Report persistence and rendering.
- Patient and examination data.
- Structures and phrases.
- Standard templates.
- Structured fields and measurements.
- Manual editing components.
- Ordering and stable identifiers.
- Approval and rejection.
- History and undo.
- Printing.
- Synchronization.
- Marina activation/deactivation.
- Existing desktop prototype.

Build a reusable natural-language command layer that maps pt-BR expressions to existing application operations.

It must handle:
- Intent recognition.
- Entity and context resolution.
- Stable ID and display position resolution.
- Phrase and structure operations.
- Measurement operations.
- Approval and rejection.
- Undo and history.
- Activation and deactivation.
- Existing service execution.

The AI must never manipulate report data outside validated application services and business logic.

### Development Principles

- Reuse existing code, services, and components.
- Do not duplicate business logic.
- Do not create parallel report, phrase, measurement, or approval engines.
- Do not create a separate mobile report model or print template.
- Preserve backward compatibility.
- Avoid unnecessary modules and dependencies.
- Preserve validated desktop workflows.
- Build incrementally.
- Create reusable components and libraries where appropriate.
- Inspect before rewriting existing code.

## 21. Mandatory Data Integrity

Every operation must preserve:

- Phrase-to-structure relationships.
- Structure-to-children relationships.
- Measurement-to-phrase associations.
- Stable identifiers.
- Correct display positions.
- Approval states.
- History and audit information.
- Desktop/mobile consistency.
- Complete report content.
- Original print template.

Deactivating Marina must never disable manual editing.

Reactivating Marina must never overwrite manual changes.

If an operation could violate data integrity, do not execute it. Explain the limitation and request guidance.

## 22. Acceptance Criteria

Implementation is acceptable only when:

1. Desktop and mobile use the same report model and business rules.
2. Mobile provides compact editing without losing report content.
3. Mobile preserves all manual editing functionality.
4. Both platforms load the same validated anatomical templates.
5. Structured phrases retain all fields, including empty fields.
6. Text and measurement values can be edited independently.
7. Semantic phrase search returns all relevant options.
8. Phrase and structure ordering operate independently.
9. Moving structures carries all their children.
10. Stable IDs remain unchanged after reordering.
11. Approval and rejection preserve the correct scope.
12. Undo restores previous states without damaging unrelated changes.
13. Combined commands execute correctly.
14. Marina can be activated and deactivated by voice and interface control.
15. Manual editing works completely while Marina is inactive.
16. Reactivation preserves manual work and current context.
17. Provisional changes synchronize between platforms.
18. History and approval states synchronize correctly.
19. Mobile printing reproduces the complete desktop template.
20. Only approved report content is printed.
21. No AI operation permanently modifies a report without doctor approval.
22. Existing validated desktop functionality remains intact.

## 23. Final Development Instructions

**Do not start by creating a new architecture or modifying existing functionality.**

First inspect the desktop application and prototype.

Deliver a technical assessment identifying:

1. Existing functionality.
2. Reusable components and services.
3. Required adaptations.
4. Genuinely missing functionality.
5. Shared desktop/mobile report model.
6. Compact mobile editing strategy.
7. Complete mobile printing strategy.
8. Manual operation while Marina is inactive.
9. Activation/deactivation implementation.
10. Stable IDs and display positions.
11. Independent phrase and structure ordering.
12. Provisional changes, approval, history, undo, and synchronization.

Then propose an incremental implementation plan.

Wait for authorization before making structural changes or modifying anything already validated in the desktop application.

**Final principle: One reporting system, one set of business rules, one complete report, and one printing standard. Desktop and mobile differ only in responsive presentation. Marina is optional; the doctor always retains complete control.**