# Workflow for the MathML Validator Project

## Workflow for Creating New Rules or Edit Existing ones

The rule authors create a new issue when they want a new rule or want to change an existing one. The issue should contain:

- A good description of the rule or the proposed change
- A label: `New rule` for a new rule, and `Review rule` to change an existing rule

The rule authors discuss the rule in the issue and agree on a solution. The final solution should be clearly described for the developers. It should also contain a test file with examples that can be used to test the rule. The test file should have the name `test_issue_#.epub`, where # is the number of the issue. The test file should be uploaded to the folder [test_files](../test_files/). The label should be changed to `Ready for developer`.

The lead developer has the responsibility for implementing the rule in the MathML validator. This should be done in another branch than the master branch. Questions or other issues should be discussed in the related issue.

When the rule is ready, the lead developer creates a pull request to the master branch. One of the code reviewers should be chosen as `Reviewers` in the PR. The assigned code reviewer accepts or comments on the pull request. When the PR is accepted and has been merged into the master branch, the issue should be closed.

The rule author who created the issue for the rule, is responsible for checking that the rule works as expected. If not, the issue should be reopened and the problem should be explained. The lead developer should be tagged.

When the rule is merged and checked, the rule author has the responsibility for writing a description of the rule in the file [MathML-Rule-Descriptions](./MathML-Rule-Descriptions.md).

## Check List for Test Files

The test file for a new rule or for changes to an existing one should contain examples that test the rule. It should contain examples of markup that the MathML validator should flag. It could also be helpful to include examples that the validator should not flag. If an example should not be flagged, this must be explained in the file.

A check list:

- The file should have the name `test_issue_#.epub`, where # is the number of the issue.
- Make sure the epub is valid. Use the validator in Webarch.
- Use the correct language. For example, if a rule only applies to Norwegian books, set the language to Norwegian. If the rule is language independent, use English.
